using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using K7.Server.Application.Common;
using K7.Server.Application.Common.Configuration;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Settings;
using K7.Server.Application.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Federation;
using K7.Server.Domain.Entities.Metadatas.Files;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Interfaces;
using K7.Server.Domain.Settings;
using K7.Shared.Diagnostics;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ValidationException = K7.Server.Application.Common.Exceptions.ValidationException;
using ValidationFailure = FluentValidation.Results.ValidationFailure;

namespace K7.Server.Application.Features.DiagnosticReports;

public sealed class DiagnosticReportService(
    IApplicationDbContext context,
    IServerSettingsService settings,
    IOptions<PathsConfiguration> paths,
    IConfiguration configuration,
    IActiveStreamTracker activeStreams,
    ITranscodeJobManager transcodeJobs,
    IFfmpegCapabilitiesService ffmpeg,
    IIdentityService identity,
    IUser user,
    ILogger<DiagnosticReportService> logger)
{
    public const int MaxArchivesPerUser = 5;
    public const long MaxArchiveBytes = 8 * 1024 * 1024;
    public const long MaxTotalBytes = 200L * 1024 * 1024;
    public static readonly TimeSpan Retention = TimeSpan.FromDays(14);
    public static readonly TimeSpan LogWindow = TimeSpan.FromMinutes(30);
    public const int MaxLogExcerptBytes = 2 * 1024 * 1024;

    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly PathsConfiguration _paths = paths.Value;

    public async Task<string> GetOrCreateRedactionKeyAsync(CancellationToken cancellationToken)
    {
        var existing = await settings.GetAsync(ServerSettingKeys.DiagnosticRedactionKey, cancellationToken);
        if (!string.IsNullOrWhiteSpace(existing))
            return existing;

        await Gate.WaitAsync(cancellationToken);
        try
        {
            existing = await settings.GetAsync(ServerSettingKeys.DiagnosticRedactionKey, cancellationToken);
            if (!string.IsNullOrWhiteSpace(existing))
                return existing;

            var created = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            await settings.SetAsync(ServerSettingKeys.DiagnosticRedactionKey, created, cancellationToken);
            return created;
        }
        finally
        {
            Gate.Release();
        }
    }

    public async Task<DiagnosticReportFileDto> SubmitAsync(ClientDiagnosticReportPayload payload, CancellationToken cancellationToken)
    {
        var userId = await user.GetIdAsync(cancellationToken)
            ?? throw new UnauthorizedAccessException();

        var key = await GetOrCreateRedactionKeyAsync(cancellationToken);
        var createdAt = DateTimeOffset.UtcNow;
        var id = Guid.NewGuid();
        var deviceId = await ResolveDeviceIdAsync(payload.DeviceId, cancellationToken);

        var recentPlaybacks = payload.IncludesPlayback
            ? await LoadRecentPlaybacksAsync(key, userId, deviceId, 5, cancellationToken)
            : [];
        var clientZip = BuildClientZip(payload, key, createdAt, recentPlaybacks);
        if (clientZip.Length > MaxArchiveBytes)
            throw new ValidationException([new ValidationFailure("ClientLog", "The report is too large.")]);

        if (!payload.Store)
        {
            return new DiagnosticReportFileDto
            {
                FileName = "k7-report.zip",
                Bytes = clientZip
            };
        }

        var serverZip = await BuildServerZipAsync(key, createdAt, userId, deviceId, cancellationToken);
        var directory = Path.Combine(_paths.Logs, "support", id.ToString("N"));
        Directory.CreateDirectory(directory);
        var clientRelative = Path.Combine("support", id.ToString("N"), "client.zip");
        var serverRelative = Path.Combine("support", id.ToString("N"), "server.zip");

        await File.WriteAllBytesAsync(Path.Combine(_paths.Logs, clientRelative), clientZip, cancellationToken);
        await File.WriteAllBytesAsync(Path.Combine(_paths.Logs, serverRelative), serverZip, cancellationToken);

        var archive = new ClientDiagnosticArchive
        {
            Id = id,
            UserId = userId,
            DeviceId = deviceId,
            CreatedAt = createdAt,
            SizeBytes = clientZip.Length + serverZip.Length,
            ClientVersion = Trim(payload.ClientVersion, 64),
            Platform = Trim(payload.Platform, 64),
            IncludesPlayback = payload.IncludesPlayback,
            ClientZipRelativePath = clientRelative.Replace('\\', '/'),
            ServerZipRelativePath = serverRelative.Replace('\\', '/')
        };

        context.ClientDiagnosticArchives.Add(archive);
        await context.SaveChangesAsync(cancellationToken);
        await EnforceQuotasAsync(cancellationToken);

        return new DiagnosticReportFileDto
        {
            FileName = "k7-report.zip",
            Bytes = clientZip,
            ReportId = id
        };
    }

    public async Task<IReadOnlyList<ClientDiagnosticReportListItemDto>> ListAsync(CancellationToken cancellationToken)
    {
        var rows = await context.ClientDiagnosticArchives
            .AsNoTracking()
            .OrderByDescending(archive => archive.CreatedAt)
            .Select(archive => new
            {
                archive.Id,
                archive.UserId,
                DisplayName = archive.User.DisplayName,
                archive.User.IdentityUserId,
                archive.DeviceId,
                DeviceName = archive.Device != null ? archive.Device.DeviceName : null,
                archive.CreatedAt,
                archive.ClientVersion,
                archive.Platform,
                archive.IncludesPlayback,
                archive.SizeBytes
            })
            .ToListAsync(cancellationToken);

        var users = rows
            .GroupBy(row => row.UserId)
            .Select(group => new User
            {
                Id = group.Key,
                DisplayName = group.First().DisplayName,
                IdentityUserId = group.First().IdentityUserId
            })
            .ToList();
        var names = await LocalUserDisplayNameHelper.ResolveManyAsync(identity, users, cancellationToken);

        return rows.Select(row => new ClientDiagnosticReportListItemDto
        {
            Id = row.Id,
            UserId = row.UserId,
            DeviceId = row.DeviceId,
            UserName = names.GetValueOrDefault(row.UserId) ?? "",
            DeviceName = row.DeviceName,
            CreatedAt = row.CreatedAt,
            ClientVersion = row.ClientVersion,
            Platform = row.Platform,
            IncludesPlayback = row.IncludesPlayback,
            SizeBytes = row.SizeBytes
        }).ToList();
    }

    public async Task<DiagnosticReportFileDto> DownloadCoupleAsync(Guid id, CancellationToken cancellationToken)
    {
        var archive = await LoadAuthorizedAsync(id, cancellationToken);
        var clientZip = await ReadStoredAsync(archive.ClientZipRelativePath, cancellationToken);
        var serverZip = await ReadStoredAsync(archive.ServerZipRelativePath, cancellationToken);
        return new DiagnosticReportFileDto
        {
            FileName = "k7-report-" + archive.Id.ToString("N") + ".zip",
            Bytes = Couple(clientZip, serverZip, archive.CreatedAt, frozen: true)
        };
    }

    public async Task<DiagnosticReportFileDto> DownloadServerAsync(CancellationToken cancellationToken)
    {
        var key = await GetOrCreateRedactionKeyAsync(cancellationToken);
        var createdAt = DateTimeOffset.UtcNow;
        var serverZip = await BuildServerZipAsync(key, createdAt, userId: null, deviceId: null, cancellationToken);
        return new DiagnosticReportFileDto
        {
            FileName = "k7-server-report.zip",
            Bytes = Couple([], serverZip, createdAt, frozen: false)
        };
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var archive = await LoadAuthorizedAsync(id, cancellationToken);
        context.ClientDiagnosticArchives.Remove(archive);
        await context.SaveChangesAsync(cancellationToken);
        DeleteDirectory(archive);
    }

    public async Task EnforceQuotasAsync(CancellationToken cancellationToken)
    {
        var cutoff = DateTimeOffset.UtcNow - Retention;
        var expired = await context.ClientDiagnosticArchives
            .Where(archive => archive.CreatedAt < cutoff)
            .ToListAsync(cancellationToken);

        foreach (var archive in expired)
        {
            context.ClientDiagnosticArchives.Remove(archive);
            DeleteDirectory(archive);
        }

        var grouped = await context.ClientDiagnosticArchives
            .GroupBy(archive => archive.UserId)
            .Select(group => new
            {
                UserId = group.Key,
                Count = group.Count()
            })
            .Where(group => group.Count > MaxArchivesPerUser)
            .ToListAsync(cancellationToken);

        foreach (var group in grouped)
        {
            var overflow = await context.ClientDiagnosticArchives
                .Where(archive => archive.UserId == group.UserId)
                .OrderByDescending(archive => archive.CreatedAt)
                .Skip(MaxArchivesPerUser)
                .ToListAsync(cancellationToken);

            foreach (var archive in overflow)
            {
                context.ClientDiagnosticArchives.Remove(archive);
                DeleteDirectory(archive);
            }
        }

        await context.SaveChangesAsync(cancellationToken);

        var total = await context.ClientDiagnosticArchives.SumAsync(archive => (long?)archive.SizeBytes, cancellationToken) ?? 0;
        while (total > MaxTotalBytes)
        {
            var oldest = await context.ClientDiagnosticArchives
                .OrderBy(archive => archive.CreatedAt)
                .FirstOrDefaultAsync(cancellationToken);
            if (oldest is null)
                break;

            total -= oldest.SizeBytes;
            context.ClientDiagnosticArchives.Remove(oldest);
            DeleteDirectory(oldest);
            await context.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task<ClientDiagnosticArchive> LoadAuthorizedAsync(Guid id, CancellationToken cancellationToken)
    {
        var archive = await context.ClientDiagnosticArchives
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new NotFoundException(id.ToString(), nameof(ClientDiagnosticArchive));

        var userId = await user.GetIdAsync(cancellationToken);
        var isAdmin = user.IsInRole(Roles.Administrator);
        if (!isAdmin && archive.UserId != userId)
            throw new ForbiddenAccessException();

        return archive;
    }

    private async Task<Guid?> ResolveDeviceIdAsync(Guid? deviceId, CancellationToken cancellationToken)
    {
        if (deviceId is null)
            return null;

        var exists = await context.Devices.AsNoTracking().AnyAsync(device => device.Id == deviceId, cancellationToken);
        return exists ? deviceId : null;
    }

    private byte[] BuildClientZip(
        ClientDiagnosticReportPayload payload,
        string key,
        DateTimeOffset createdAt,
        IReadOnlyList<object> recentPlaybacks)
    {
        var entries = new List<(string Path, string Content)>
        {
            ("manifest.json", Redact(JsonSerializer.Serialize(new
            {
                createdAt,
                clientVersion = Trim(payload.ClientVersion, 64),
                platform = Trim(payload.Platform, 64),
                operatingSystem = Trim(payload.OperatingSystem, 128),
                locale = Trim(payload.Locale, 32),
                screen = Trim(payload.Screen, 32)
            }, JsonOptions), key)),
            ("config.json", Redact(Pretty(Trim(payload.ConfigJson, 200_000)), key)),
            ("logs/client.log", Redact(Trim(payload.ClientLog, 1_000_000), key))
        };

        if (!string.IsNullOrWhiteSpace(payload.AuthLog))
            entries.Add(("logs/auth.log", Redact(Trim(payload.AuthLog, 256_000), key)));

        if (!string.IsNullOrWhiteSpace(payload.JsExceptionsLog))
            entries.Add(("logs/js-exceptions.log", Redact(Trim(payload.JsExceptionsLog, 256_000), key)));

        if (payload.IncludesPlayback)
            entries.Add(("playbacks.json", Redact(JsonSerializer.Serialize(recentPlaybacks, JsonOptions), key)));

        if (payload.IncludesPlayback && !string.IsNullOrWhiteSpace(payload.PlaybackJson))
            entries.Add(("playback.json", Redact(Pretty(Trim(payload.PlaybackJson, 200_000)), key)));

        return DiagnosticArchiveZip.Create(entries);
    }

    private async Task<byte[]> BuildServerZipAsync(
        string key,
        DateTimeOffset createdAt,
        Guid? userId,
        Guid? deviceId,
        CancellationToken cancellationToken)
    {
        FfmpegCapabilitiesDto? ffmpegInfo = null;
        try
        {
            ffmpegInfo = await ffmpeg.GetCapabilitiesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Diagnostic report skipped ffmpeg capabilities");
        }

        var libraryCount = await context.Libraries.AsNoTracking().CountAsync(cancellationToken);
        var mediaCount = await context.Medias.AsNoTracking().CountAsync(cancellationToken);
        var fileCount = await context.IndexedFiles.AsNoTracking().CountAsync(cancellationToken);
        var failedTasks = await context.BackgroundTasks.AsNoTracking()
            .CountAsync(task => task.Status == BackgroundTaskStatus.Failed, cancellationToken);

        var sessionRows = await LoadRecentPlaybacksAsync(key, userId, deviceId, 10, cancellationToken);

        var streams = activeStreams.GetActiveStreams().Select(stream => new
        {
            sessionId = Id(stream.SessionId, key),
            indexedFileId = stream.IndexedFileId is Guid fileId ? Id(fileId, key) : null,
            deviceClient = stream.DeviceClient,
            deviceType = stream.DeviceType,
            stream.Position,
            stream.Duration,
            stream.State,
            stream.PlaybackRate,
            stream.AudioTrackIndex,
            stream.SubtitleTrackIndex,
            decision = Slim(stream.StreamDecision)
        });

        var jobs = transcodeJobs.GetDiagnosticSnapshots().Select(job => new
        {
            jobId = Id(job.JobId, key),
            indexedFileId = Id(job.IndexedFileId, key),
            job.Quality,
            job.VideoCodec,
            job.AudioCodec,
            job.IsAudioOnly,
            job.IsFfmpegRunning,
            job.IsCopyRemux,
            job.TargetSegmentIndex,
            job.LastRequestedSegmentIndex,
            job.GeneratingFromSegmentIndex,
            job.GeneratingUntilSegmentIndex,
            job.WindowStartIndex
        });

        var manifest = new
        {
            createdAt,
            version = ServerVersionLabel(),
            os = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
            architecture = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString(),
            runtime = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
            databaseProvider = configuration["Database:Provider"],
            ffmpegVersion = ffmpegInfo?.FfmpegVersion
        };

        var featureFlags = await settings.GetFeatureFlagsAsync(cancellationToken);
        var config = new
        {
            localSignIn = configuration.GetValue("Authentication:Local:SignInEnabled", true),
            registration = configuration.GetValue("Authentication:Local:RegistrationEnabled", true),
            oidcEnabled = configuration.GetValue("Authentication:Oidc:Enabled", false),
            featureFlags,
            transcode = await ReadSettingObjectAsync(ServerSettingKeys.TranscodeSettings, new TranscodeSettingsDto(), cancellationToken),
            videoPlayback = await ReadSettingObjectAsync(ServerSettingKeys.VideoPlaybackPolicy, new VideoPlaybackPolicySettingsDto(), cancellationToken),
            audioPlayback = await ReadSettingObjectAsync(ServerSettingKeys.AudioPlaybackPolicy, new AudioPlaybackPolicySettingsDto(), cancellationToken),
            hardwareAccelerators = ffmpegInfo?.HardwareAccelerators,
            videoEncoders = ffmpegInfo?.AvailableHardwareEncoders,
            cudaScale = ffmpegInfo?.CudaScaleFilterAvailable
        };

        var health = new
        {
            libraryCount,
            mediaCount,
            indexedFileCount = fileCount,
            failedBackgroundTasks = failedTasks
        };

        var entries = new List<(string Path, string Content)>
        {
            ("manifest.json", Redact(JsonSerializer.Serialize(manifest, JsonOptions), key)),
            ("config.json", Redact(JsonSerializer.Serialize(config, JsonOptions), key)),
            ("streams.json", Redact(JsonSerializer.Serialize(streams, JsonOptions), key)),
            ("jobs.json", Redact(JsonSerializer.Serialize(jobs, JsonOptions), key)),
            ("sessions.json", Redact(JsonSerializer.Serialize(sessionRows, JsonOptions), key)),
            ("health.json", JsonSerializer.Serialize(health, JsonOptions)),
            ("logs/excerpt.log", Redact(ReadLogExcerpt(createdAt), key))
        };

        return DiagnosticArchiveZip.Create(entries);
    }

    private string ReadLogExcerpt(DateTimeOffset until)
    {
        if (string.IsNullOrWhiteSpace(_paths.Logs) || !Directory.Exists(_paths.Logs))
            return "";

        var files = Directory.EnumerateFiles(_paths.Logs, "log*.log", SearchOption.TopDirectoryOnly)
            .Select(path => new FileInfo(path))
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .Take(4)
            .OrderBy(file => file.LastWriteTimeUtc)
            .ToList();

        var builder = new StringBuilder();
        foreach (var file in files)
        {
            try
            {
                using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                if (stream.Length > MaxLogExcerptBytes)
                    stream.Seek(-MaxLogExcerptBytes, SeekOrigin.End);

                using var reader = new StreamReader(stream);
                builder.Append(reader.ReadToEnd());
                builder.Append('\n');
            }
            catch (IOException ex)
            {
                logger.LogWarning(ex, "Diagnostic report could not read log {LogFile}", file.Name);
            }
        }

        return DiagnosticLogWindow.Extract(builder.ToString(), until, LogWindow, MaxLogExcerptBytes);
    }

    private static byte[] Couple(byte[] clientZip, byte[] serverZip, DateTimeOffset createdAt, bool frozen)
    {
        var index = new StringBuilder()
            .Append("K7 diagnostic report").Append('\n')
            .Append("Created: ").Append(createdAt.ToString("O")).Append('\n')
            .Append('\n');

        if (clientZip.Length > 0)
        {
            index.Append("client/").Append('\n')
                .Append("  Device report: manifest, config, logs, optional recent playbacks.").Append('\n');
        }

        index.Append("server/").Append('\n')
            .Append(frozen
                ? "  Server excerpt frozen at the same time as the client report."
                : "  Server excerpt generated on demand, not tied to a client report.")
            .Append('\n')
            .Append('\n')
            .Append("Names, titles, paths, addresses, and secrets are replaced with stable labels.")
            .Append('\n')
            .Append("The same label in client and server means the same value on this server.")
            .Append('\n');

        return DiagnosticArchiveZip.Combine(clientZip, serverZip, index.ToString());
    }

    private async Task<byte[]> ReadStoredAsync(string relativePath, CancellationToken cancellationToken)
    {
        var fullPath = Path.Combine(_paths.Logs, relativePath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(fullPath))
            return [];

        return await File.ReadAllBytesAsync(fullPath, cancellationToken);
    }

    private void DeleteDirectory(ClientDiagnosticArchive archive)
    {
        var relative = archive.ClientZipRelativePath.Replace('/', Path.DirectorySeparatorChar);
        var directory = Path.GetDirectoryName(Path.Combine(_paths.Logs, relative));
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
            return;

        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (IOException ex)
        {
            logger.LogWarning(ex, "Diagnostic report files could not be deleted for {ArchiveId}", archive.Id);
        }
    }

    private static string Redact(string? text, string key) => DiagnosticRedactor.Redact(text, key);

    private static string Id(Guid value, string key) => DiagnosticRedactor.Token("id", value.ToString("N"), key);

    private static object? Slim(StreamDecisionDto? decision) => decision is null
        ? null
        : new
        {
            mode = decision.Mode.ToString(),
            reason = decision.Reason.ToString(),
            decision.SourceVideoCodec,
            decision.SourceAudioCodec,
            decision.StreamVideoCodec,
            decision.StreamAudioCodec,
            decision.SourceResolution,
            decision.StreamResolution,
            decision.Bitrate,
            decision.AudioChannelLayout,
            decision.StreamAudioChannels,
            decision.SubtitleCodec,
            decision.IsSubtitleBurnIn,
            decision.VideoEncoder,
            decision.IsHardwareAccelerated,
            decision.AudioEncoder
        };

    private static string Trim(string? value, int max)
    {
        if (string.IsNullOrEmpty(value))
            return "";

        return value.Length <= max ? value : value[^max..];
    }

    private async Task<IReadOnlyList<object>> LoadRecentPlaybacksAsync(
        string key,
        Guid? userId,
        Guid? deviceId,
        int take,
        CancellationToken cancellationToken)
    {
        var sessionQuery = context.MediaPlaybackSessions.AsNoTracking().AsQueryable();
        if (userId is Guid ownerId)
            sessionQuery = sessionQuery.Where(session => session.UserId == ownerId);
        if (deviceId is Guid currentDevice)
            sessionQuery = sessionQuery.Where(session => session.DeviceId == currentDevice);

        var sessions = await sessionQuery
            .OrderByDescending(session => session.LastUpdateAt)
            .Take(take)
            .Select(session => new
            {
                session.SessionId,
                session.MediaId,
                session.StartedAt,
                session.State,
                session.PositionSeconds,
                session.DurationSeconds,
                session.Details
            })
            .ToListAsync(cancellationToken);

        var sessionIds = sessions.Select(session => session.SessionId).ToList();
        var links = sessionIds.Count == 0
            ? []
            : await context.StreamSessions.AsNoTracking()
                .Where(stream => sessionIds.Contains(stream.Id))
                .Select(stream => new { stream.Id, stream.IndexedFileId, stream.RemoteIndexedFileId })
                .ToListAsync(cancellationToken);

        var fileIds = links
            .Where(link => link.IndexedFileId is not null)
            .Select(link => link.IndexedFileId!.Value)
            .Distinct()
            .ToList();
        var remoteIds = links
            .Where(link => link.RemoteIndexedFileId is not null)
            .Select(link => link.RemoteIndexedFileId!.Value)
            .Distinct()
            .ToList();

        var localFiles = await LoadLocalFileMetadataAsync(fileIds, key, cancellationToken);
        var remoteFiles = await LoadRemoteFileMetadataAsync(remoteIds, key, cancellationToken);
        var linkBySession = links.ToDictionary(link => link.Id);

        return sessions.Select(session =>
        {
            linkBySession.TryGetValue(session.SessionId, out var link);
            object? file = null;
            if (link?.IndexedFileId is Guid fileId)
                localFiles.TryGetValue(fileId, out file);
            else if (link?.RemoteIndexedFileId is Guid remoteId)
                remoteFiles.TryGetValue(remoteId, out file);

            return (object)new
            {
                sessionId = Id(session.SessionId, key),
                mediaId = Id(session.MediaId, key),
                startedAt = session.StartedAt,
                state = session.State.ToString(),
                positionSeconds = session.PositionSeconds,
                durationSeconds = session.DurationSeconds,
                isTranscode = session.Details?.IsTranscode,
                videoDecision = session.Details?.VideoDecision,
                audioDecision = session.Details?.AudioDecision,
                transcodeReason = session.Details?.TranscodeReason?.ToString(),
                bitrate = session.Details?.Bitrate,
                sourceVideoCodec = session.Details?.SourceVideoCodec,
                sourceAudioCodec = session.Details?.SourceAudioCodec,
                sourceVideoWidth = session.Details?.SourceVideoWidth,
                sourceVideoHeight = session.Details?.SourceVideoHeight,
                streamVideoCodec = session.Details?.StreamVideoCodec,
                streamAudioCodec = session.Details?.StreamAudioCodec,
                audioChannelLayout = session.Details?.AudioChannelLayout,
                file
            };
        }).ToList();
    }

    private async Task<Dictionary<Guid, object>> LoadLocalFileMetadataAsync(
        List<Guid> fileIds,
        string key,
        CancellationToken cancellationToken)
    {
        if (fileIds.Count == 0)
            return [];

        var files = await context.IndexedFiles.AsNoTracking()
            .Where(file => fileIds.Contains(file.Id))
            .Select(file => new { file.Id, file.Extension, file.Size })
            .ToListAsync(cancellationToken);

        var videos = await context.FileMetadatas.AsNoTracking()
            .OfType<VideoFileMetadata>()
            .Where(metadata => fileIds.Contains(metadata.IndexedFileId))
            .Include(metadata => metadata.VideoTracks)
            .Include(metadata => metadata.AudioTracks)
            .Include(metadata => metadata.SubtitleTracks)
            .ToListAsync(cancellationToken);

        var audios = await context.FileMetadatas.AsNoTracking()
            .OfType<AudioFileMetadata>()
            .Where(metadata => fileIds.Contains(metadata.IndexedFileId))
            .Include(metadata => metadata.AudioTrack)
            .ToListAsync(cancellationToken);

        var videoByFile = videos.ToDictionary(metadata => metadata.IndexedFileId);
        var audioByFile = audios.ToDictionary(metadata => metadata.IndexedFileId);
        var result = new Dictionary<Guid, object>();
        foreach (var file in files)
        {
            if (videoByFile.TryGetValue(file.Id, out var video))
            {
                result[file.Id] = new
                {
                    indexedFileId = Id(file.Id, key),
                    file.Extension,
                    sizeBytes = file.Size,
                    type = "video",
                    video.Container,
                    durationSeconds = video.Duration.TotalSeconds,
                    video.VideoBitrate,
                    resolution = video.VideoResolution.ToString(),
                    videoTracks = video.VideoTracks
                        .OrderBy(track => track.Index)
                        .Select(track => new
                        {
                            track.Index,
                            track.IsDefault,
                            track.Width,
                            track.Height,
                            track.Codec,
                            track.Profile,
                            track.Level,
                            track.PixelFormat,
                            track.BitDepth,
                            track.FrameRate
                        }),
                    audioTracks = video.AudioTracks
                        .OrderBy(track => track.Index)
                        .Select(track => new
                        {
                            track.Index,
                            track.IsDefault,
                            track.Language,
                            track.Codec,
                            track.Channels,
                            track.ChannelLayout,
                            track.SampleRateHz,
                            track.Profile
                        }),
                    subtitleTracks = video.SubtitleTracks
                        .OrderBy(track => track.Index)
                        .Select(track => new
                        {
                            track.Index,
                            track.IsDefault,
                            track.Language,
                            track.Codec,
                            track.IsTextBased,
                            track.IsForced,
                            track.IsHearingImpaired
                        }),
                    chapters = video.Chapters?.Select(chapter => new
                    {
                        chapter.StartSeconds,
                        chapter.EndSeconds
                    })
                };
            }
            else if (audioByFile.TryGetValue(file.Id, out var audio))
            {
                result[file.Id] = new
                {
                    indexedFileId = Id(file.Id, key),
                    file.Extension,
                    sizeBytes = file.Size,
                    type = "audio",
                    audio.Container,
                    durationSeconds = audio.Duration.TotalSeconds,
                    audioTrack = audio.AudioTrack is null
                        ? null
                        : new
                        {
                            audio.AudioTrack.Index,
                            audio.AudioTrack.IsDefault,
                            audio.AudioTrack.Language,
                            audio.AudioTrack.Codec,
                            audio.AudioTrack.Channels,
                            audio.AudioTrack.ChannelLayout,
                            audio.AudioTrack.SampleRateHz,
                            audio.AudioTrack.Profile
                        }
                };
            }
        }

        return result;
    }

    private async Task<Dictionary<Guid, object>> LoadRemoteFileMetadataAsync(
        List<Guid> remoteIds,
        string key,
        CancellationToken cancellationToken)
    {
        if (remoteIds.Count == 0)
            return [];

        var remotes = await context.RemoteIndexedFiles.AsNoTracking()
            .Where(file => remoteIds.Contains(file.Id))
            .Select(file => new
            {
                file.Id,
                file.Extension,
                file.Size,
                file.Container,
                file.Duration,
                file.VideoBitrate,
                file.VideoResolution
            })
            .ToListAsync(cancellationToken);

        return remotes.ToDictionary(
            file => file.Id,
            file => (object)new
            {
                indexedFileId = Id(file.Id, key),
                type = "remote",
                file.Extension,
                sizeBytes = file.Size,
                file.Container,
                durationSeconds = file.Duration?.TotalSeconds,
                file.VideoBitrate,
                resolution = file.VideoResolution?.ToString()
            });
    }

    private async Task<T> ReadSettingObjectAsync<T>(SettingKey<string> key, T fallback, CancellationToken cancellationToken)
        where T : class
    {
        var json = await settings.GetAsync(key, cancellationToken);
        if (string.IsNullOrWhiteSpace(json))
            return fallback;

        return JsonSerializer.Deserialize<T>(json) ?? fallback;
    }

    private static string Pretty(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return "";

        try
        {
            using var document = JsonDocument.Parse(json);
            return JsonSerializer.Serialize(document, JsonOptions);
        }
        catch (JsonException)
        {
            return json;
        }
    }

    private static string ServerVersionLabel()
    {
        var version = typeof(DiagnosticReportService).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? typeof(DiagnosticReportService).Assembly.GetName().Version?.ToString();
        if (string.IsNullOrWhiteSpace(version))
            return "unknown";

        var plus = version.IndexOf('+');
        if (plus > 0)
            version = version[..plus];

        // 1.18.0.0 matches the IPv4 redactor. A three-part version does not.
        if (version.Count(static c => c == '.') == 3 && version.EndsWith(".0", StringComparison.Ordinal))
            version = version[..^2];

        return version;
    }
}
