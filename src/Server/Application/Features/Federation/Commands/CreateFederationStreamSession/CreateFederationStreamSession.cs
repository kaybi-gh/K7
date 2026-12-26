using K7.Server.Application.Common;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Features.BackgroundTasks.Commands.CreateBackgroundTask;
using K7.Server.Application.Features.IndexedFiles.Commands.BackfillVideoFrameRate;
using K7.Server.Application.Features.IndexedFiles.Commands.ComputeHlsSegments;
using K7.Server.Application.Features.IndexedFiles.Queries.GetStreamUri;
using K7.Server.Application.Helpers;
using K7.Server.Application.Services;
using K7.Server.Domain.Common;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Devices;
using K7.Server.Domain.Entities.MediaFormats;
using K7.Server.Domain.Entities.Metadatas.Files;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Devices;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Dtos.Requests;
using K7.Shared.QueryBuilders;
using OperatingSystem = K7.Server.Domain.Enums.OperatingSystem;

namespace K7.Server.Application.Features.Federation.Commands.CreateFederationStreamSession;

public record CreateFederationStreamSessionCommand(
    string? ClientId,
    CreateFederationStreamSessionRequest Request) : IRequest<CreateFederationStreamSessionResult>;

public record CreateFederationStreamSessionResult(StreamingSessionDto Session, string Location);

public class CreateFederationStreamSessionCommandHandler(
    IPeerAuthorizationService peerAuthorization,
    IApplicationDbContext context,
    ISender sender,
    IActiveStreamTracker activeStreamTracker,
    IVideoTranscodingPolicy transcodingPolicy)
    : IRequestHandler<CreateFederationStreamSessionCommand, CreateFederationStreamSessionResult>
{
    public async Task<CreateFederationStreamSessionResult> Handle(
        CreateFederationStreamSessionCommand command,
        CancellationToken cancellationToken)
    {
        var peer = await peerAuthorization.RequireInboundPeerAsync(command.ClientId, cancellationToken);
        var indexedFile = await peerAuthorization.RequireFileAccessibleToPeerAsync(
            peer.Id, command.Request.IndexedFileId, cancellationToken);

        await peerAuthorization.EnsureConcurrentStreamQuotaAsync(peer.Id, indexedFile.LibraryId, cancellationToken);

        var deviceCapabilities = BuildPlaybackCapabilities(command.Request.DeviceCapabilities);
        var virtualDevice = new Device
        {
            Id = Guid.NewGuid(),
            ClientType = command.Request.ClientType == ClientType.Unknown
                ? ClientType.Web
                : command.Request.ClientType,
            OperatingSystem = command.Request.OperatingSystem,
            PlaybackCapabilities = deviceCapabilities
        };

        var assignedExecution = peer.FederatedPlaybackExecution;

        var session = new StreamSession
        {
            Id = Guid.NewGuid(),
            IndexedFileId = indexedFile.Id,
            PeerServerId = peer.Id,
            FederatedPlaybackExecution = assignedExecution,
            State = PlaybackState.Idle,
            Position = 0,
            PlaybackSettingsJson = "{}"
        };

        context.StreamSessions.Add(session);
        await context.SaveChangesAsync(cancellationToken);

        IndexedFileStreamUri streamUri;
        StreamDecisionDto? streamDecision = null;
        double duration = 0;

        if (indexedFile.FileMetadata is AudioFileMetadata audioMeta)
        {
            await context.Entry(audioMeta).Reference(a => a.AudioTrack).LoadAsync(cancellationToken);

            var query = new GetStreamUriQuery
            {
                Id = indexedFile.Id,
                DeviceId = virtualDevice.Id,
                StreamSessionId = session.Id,
                AudioTrackIndex = command.Request.AudioTrackIndex
            };

            var (uri, decision) = GetStreamUriQueryHandler.GetAudioFileStreamUri(virtualDevice, indexedFile, audioMeta, query);
            streamUri = uri;
            streamDecision = decision;
            duration = audioMeta.Duration.TotalSeconds;
        }
        else if (indexedFile.FileMetadata is VideoFileMetadata videoMeta)
        {
            await context.Entry(videoMeta).Collection(v => v.AudioTracks).LoadAsync(cancellationToken);
            await context.Entry(videoMeta).Collection(v => v.VideoTracks).LoadAsync(cancellationToken);
            await context.Entry(videoMeta).Collection(v => v.SubtitleTracks).LoadAsync(cancellationToken);

            var hlsSegmentsAvailable = await context.HlsSegments
                .AnyAsync(s => s.IndexedFileId == indexedFile.Id, cancellationToken);

            if (!hlsSegmentsAvailable)
            {
                // Peer execution remux/transcode on the requester needs the origin keyframe
                // grid immediately. Equal-length fallback causes A/V desync and reverse seeks.
                // Compute inline (local ffprobe) before returning the session.
                if (assignedExecution == FederatedPlaybackExecution.Peer)
                {
                    await sender.Send(new ComputeHlsSegmentsCommand
                    {
                        Id = indexedFile.Id,
                        SegmentsDuration = TimeSpan.FromMilliseconds(HlsSegmentHelper.TargetSegmentDurationMs)
                    }, cancellationToken);
                    hlsSegmentsAvailable = await context.HlsSegments
                        .AnyAsync(s => s.IndexedFileId == indexedFile.Id, cancellationToken);
                }
                else
                {
                    await sender.Send(new CreateBackgroundTaskCommand
                    {
                        Request = new ComputeHlsSegmentsCommand
                        {
                            Id = indexedFile.Id,
                            SegmentsDuration = TimeSpan.FromMilliseconds(HlsSegmentHelper.TargetSegmentDurationMs)
                        },
                        TargetEntityId = indexedFile.Id,
                        TargetEntityTypeName = nameof(IndexedFile),
                        Lane = BackgroundTaskLane.FfmpegPrepare,
                        WorkClass = BackgroundTaskWorkClass.Prepare,
                        TriggeredBy = BackgroundTaskTriggeredBy.Federation,
                        MaxAttempts = 5
                    }, cancellationToken);
                }
            }

            var query = new GetStreamUriQuery
            {
                Id = indexedFile.Id,
                DeviceId = virtualDevice.Id,
                StreamSessionId = session.Id,
                AudioTrackIndex = command.Request.AudioTrackIndex,
                SubtitleTrackIndex = command.Request.SubtitleTrackIndex
            };

            // With peer execution the other server encodes: the library setting only protects this one.
            var transcodingAllowed = command.Request.VideoTranscodingAllowed
                && (assignedExecution == FederatedPlaybackExecution.Peer
                    || await transcodingPolicy.IsAllowedByLibraryAsync(indexedFile.LibraryId, cancellationToken));
            var (uri, decision, _) = VideoTranscodingPolicy.Negotiate(
                virtualDevice, indexedFile, videoMeta, query, hlsSegmentsAvailable, command.Request.SubtitleTrackIndex, transcodingAllowed);
            streamUri = uri;
            streamDecision = decision;
            duration = videoMeta.Duration.TotalSeconds;
        }
        else
        {
            throw new UnprocessableEntityException("Unsupported file metadata type.");
        }

        // Peer: origin only serves direct-stream (+ keyframe grid). Requester runs ffmpeg.
        if (assignedExecution == FederatedPlaybackExecution.Peer)
        {
            var container = indexedFile.FileMetadata switch
            {
                VideoFileMetadata v => v.Container,
                AudioFileMetadata a => a.Container,
                _ => null
            };
            var mimeType = container is not null
                && Constants.ContainerMimeTypeMapping.TryGetValue(container, out var mime)
                    ? mime
                    : "application/octet-stream";

            streamUri = new IndexedFileStreamUri
            {
                Uri = new Uri(GetIndexedFileDirectStreamQueryUriBuilder.Build(indexedFile.Id), UriKind.Relative),
                MimeType = mimeType,
                StreamDecision = streamDecision
            };
        }

        var media = await context.Medias
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.IndexedFiles.Any(f => f.Id == indexedFile.Id), cancellationToken);

        activeStreamTracker.Upsert(session.Id, new ActiveStreamInfo
        {
            SessionId = session.Id,
            IdentityUserId = command.ClientId!,
            UserName = peer.Name,
            MediaId = media?.Id,
            MediaTitle = media?.Title,
            MediaType = media?.GetType().Name,
            DeviceName = peer.Name,
            DeviceType = "Federation",
            StreamDecision = streamDecision,
            FederatedPlaybackExecution = assignedExecution,
            Duration = duration,
            StartedAt = DateTime.UtcNow
        });

        var playbackTracks = indexedFile.FileMetadata is VideoFileMetadata videoForTracks
            ? new
            {
                Audio = videoForTracks.AudioTracks.Select(t => t.ToAudioFileTrackDto()).ToList(),
                Subtitles = videoForTracks.SubtitleTracks.Select(t => t.ToSubtitleFileTrackDto()).ToList()
            }
            : null;

        var result = new StreamingSessionDto
        {
            Id = session.Id,
            IndexedFileId = session.IndexedFileId!.Value,
            State = session.State,
            Position = session.Position,
            PlaybackSettings = new PlaybackSettingsDto(),
            Source = streamUri with { StreamDecision = streamDecision },
            AudioTracks = playbackTracks?.Audio ?? [],
            SubtitleTracks = playbackTracks?.Subtitles ?? [],
            StreamDecision = streamDecision,
            FederatedPlaybackExecution = assignedExecution
        };
        if (indexedFile.FileMetadata is VideoFileMetadata videoTiming)
        {
            var videoDtos = videoTiming.VideoTracks.Select(t => t.ToVideoFileTrackDto()).ToList();
            if (videoDtos.Count > 0 && videoDtos.All(t => VideoFrameRate.IsMissing(t.FrameRate)))
            {
                var backfilled = await sender.Send(
                    new BackfillVideoFrameRateCommand(indexedFile.Id),
                    cancellationToken);
                if (backfilled is { Count: > 0 })
                    videoDtos = backfilled.ToList();
            }

            StreamSessionVideoTiming.CopyFrom(result, videoDtos);
        }

        return new CreateFederationStreamSessionResult(result, $"/api/federation/stream-sessions/{session.Id}");
    }

    private static DevicePlaybackCapabilities BuildPlaybackCapabilities(DevicePlaybackCapabilitiesDto dto)
    {
        var formatIds = dto.SupportedMediaFormats.Select(f => f.Id).ToList();
        return new DevicePlaybackCapabilities
        {
            SupportedMediaFormatIds = formatIds,
            // The .sup sidecar is not proxied across peers: a federated viewer still gets burn-in.
            SupportedSubtitlesCodecs = [.. dto.SupportedSubtitlesCodecs.Where(c => !BitmapSubtitleCodecs.IsPgs(c))],
            SupportsHDR = dto.SupportsHDR
        };
    }
}
