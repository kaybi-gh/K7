using K7.Server.Application.Common;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Models;
using K7.Server.Application.Features.IndexedFiles.Queries.GetHlsStreamManifest;
using K7.Server.Application.Services;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Metadatas.Files;
using K7.Server.Domain.Entities.Metadatas.Files.Tracks;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.Database.Context.Data;
using K7.Shared.Dtos;
using K7.Shared.Enums;
using MediatR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.IndexedFiles.Queries;

[TestFixture]
public class GetHlsStreamManifestQueryHandlerTests
{
    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private IMediaAccessGuard _accessGuard = null!;
    private ActiveStreamTracker _streamTracker = null!;
    private IFfmpegCapabilitiesService _ffmpegCapabilities = null!;
    private ISender _sender = null!;
    private IVideoTranscodingPolicy _transcodingPolicy = null!;
    private GetHlsStreamManifestQueryHandler _handler = null!;
    private string _mediaFilePath = null!;

    private Guid _indexedFileId;
    private Guid _libraryId;

    [SetUp]
    public async Task SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new ApplicationDbContext(options);
        await _context.Database.EnsureCreatedAsync();

        _indexedFileId = Guid.NewGuid();
        _libraryId = Guid.NewGuid();
        var groupId = Guid.NewGuid();
        var metadataId = Guid.NewGuid();

        _mediaFilePath = Path.Combine(Path.GetTempPath(), $"k7-hls-{Guid.NewGuid():N}.mp4");
        await File.WriteAllBytesAsync(_mediaFilePath, [0x00]);

        _context.LibraryGroups.Add(new LibraryGroup
        {
            Id = groupId,
            Title = "Movies",
            MediaType = LibraryMediaType.Movie
        });
        _context.Libraries.Add(new Library
        {
            Id = _libraryId,
            LibraryGroupId = groupId,
            Title = "Movies",
            MediaType = LibraryMediaType.Movie,
            RootPath = Path.GetDirectoryName(_mediaFilePath)!,
            MetadataProviderName = "tmdb",
            MetadataLanguage = "fr",
            MetadataFallbackLanguage = "en"
        });
        _context.IndexedFiles.Add(new IndexedFile
        {
            Id = _indexedFileId,
            LibraryId = _libraryId,
            Name = Path.GetFileNameWithoutExtension(_mediaFilePath),
            Extension = ".mp4",
            Path = _mediaFilePath,
            Hash = 1,
            Size = 1,
            FileMetadata = new VideoFileMetadata
            {
                Id = metadataId,
                Container = "mp4",
                VideoBitrate = 5_000_000,
                VideoResolution = VideoResolutionIdentifier._1080p,
                Duration = TimeSpan.FromHours(2),
                AudioTracks =
                [
                    new AudioFileTrack
                    {
                        Index = 0,
                        Codec = "aac",
                        Channels = 2,
                        IsDefault = true,
                        Language = "eng"
                    }
                ],
                VideoTracks =
                [
                    new VideoFileTrack
                    {
                        Index = 0,
                        Codec = "h264",
                        Width = 1920,
                        Height = 1080,
                        Profile = "high",
                        Level = 40,
                        IsDefault = true
                    }
                ]
            }
        });
        await _context.SaveChangesAsync();

        _accessGuard = Substitute.For<IMediaAccessGuard>();
        _accessGuard.EnsureAccessByIndexedFileAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);
        _streamTracker = new ActiveStreamTracker();
        _ffmpegCapabilities = Substitute.For<IFfmpegCapabilitiesService>();
        _sender = Substitute.For<ISender>();
        _transcodingPolicy = Substitute.For<IVideoTranscodingPolicy>();
        _transcodingPolicy.IsAllowedAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(true);

        _handler = new GetHlsStreamManifestQueryHandler(
            _context,
            _accessGuard,
            _streamTracker,
            _ffmpegCapabilities,
            _sender,
            _transcodingPolicy,
            NullLogger<GetHlsStreamManifestQueryHandler>.Instance);
    }

    [TearDown]
    public async Task TearDown()
    {
        _context.Dispose();
        await _connection.DisposeAsync();

        if (File.Exists(_mediaFilePath))
            File.Delete(_mediaFilePath);
    }

    [Test]
    public async Task Handle_ShouldReturn404_WhenMediaFileMissingOnDisk()
    {
        File.Delete(_mediaFilePath);

        var result = await _handler.Handle(new GetHlsStreamManifestQuery
        {
            Id = _indexedFileId,
            StreamSessionId = Guid.NewGuid()
        }, CancellationToken.None);

        result.Should().BeOfType<EmptyHttpContentResult>();
        ((EmptyHttpContentResult)result).StatusCode.Should().Be(404);
    }

    [Test]
    public async Task Handle_ShouldReturnMasterPlaylist_WhenVideoFileExists()
    {
        var sessionId = Guid.NewGuid();

        var result = await _handler.Handle(new GetHlsStreamManifestQuery
        {
            Id = _indexedFileId,
            StreamSessionId = sessionId,
            TranscodingVideoCodec = "h264"
        }, CancellationToken.None);

        result.Should().BeOfType<TextHttpContentResult>();
        var playlist = ((TextHttpContentResult)result).Content;
        playlist.Should().StartWith("#EXTM3U");
        playlist.Should().Contain("#EXT-X-MEDIA:TYPE=AUDIO");
        playlist.Should().Contain("#EXT-X-STREAM-INF");
        playlist.Should().Contain($"streamSessionId={sessionId}");
        playlist.Should().Contain("CODECS=\"avc1.");
        playlist.Should().Contain("mp4a.");
        playlist.Should().Contain("CHANNELS=");
        playlist.Should().Contain("CLOSED-CAPTIONS=NONE");
        playlist.Should().Contain("video/original/index.m3u8");
        CountStreamInf(playlist).Should().Be(1);
    }

    [Test]
    public async Task Handle_ShouldAskToWait_WhenTranscodingIsDeniedAndSegmentsAreMissing()
    {
        _transcodingPolicy.IsAllowedAsync(_libraryId, Arg.Any<CancellationToken>()).Returns(false);

        var act = () => _handler.Handle(new GetHlsStreamManifestQuery
        {
            Id = _indexedFileId,
            StreamSessionId = Guid.NewGuid()
        }, CancellationToken.None);

        await act.Should().ThrowAsync<MediaNotReadyException>();
    }

    [Test]
    public async Task Handle_ShouldKeepASingleVariant_WhenLadderIsNotAll()
    {
        var result = await _handler.Handle(new GetHlsStreamManifestQuery
        {
            Id = _indexedFileId,
            StreamSessionId = Guid.NewGuid(),
            Quality = "720p",
            LadderAll = false
        }, CancellationToken.None);

        var playlist = ((TextHttpContentResult)result).Content;
        CountStreamInf(playlist).Should().Be(1);
        playlist.Should().Contain("video/720p/index.m3u8");
        playlist.Should().NotContain("video/1080p/index.m3u8");
        playlist.Should().NotContain("video/480p/index.m3u8");
    }

    [Test]
    public async Task Handle_ShouldListEveryEncodeRung_WhenLadderAllAndRemuxIsUnavailable()
    {
        var result = await _handler.Handle(new GetHlsStreamManifestQuery
        {
            Id = _indexedFileId,
            StreamSessionId = Guid.NewGuid(),
            Quality = "720p",
            LadderAll = true,
            VideoCodecsOnly = true
        }, CancellationToken.None);

        var playlist = ((TextHttpContentResult)result).Content;
        CountStreamInf(playlist).Should().BeGreaterThan(1);
        playlist.Should().Contain("video/1080p/index.m3u8");
        playlist.Should().Contain("video/720p/index.m3u8");
        playlist.Should().Contain("video/144p/index.m3u8");
        playlist.Should().NotContain("video/2160p/index.m3u8");
        playlist.Should().NotContain("video/original/index.m3u8");
        CountAudioGroups(playlist).Should().Be(1);
        IndexOfStream(playlist, "video/720p/index.m3u8")
            .Should().BeLessThan(IndexOfStream(playlist, "video/1080p/index.m3u8"));
    }

    [Test]
    public async Task Handle_ShouldIncludeRemuxAndSharedAudio_WhenLadderAllAndSegmentsExist()
    {
        var metadataId = await _context.IndexedFiles
            .Where(file => file.Id == _indexedFileId)
            .Select(file => file.FileMetadata!.Id)
            .FirstAsync();
        _context.HlsSegments.Add(new HlsSegment
        {
            IndexedFileId = _indexedFileId,
            FileMetadataId = metadataId,
            Number = 0,
            StartTimestamp = 0,
            Duration = 6000
        });
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(new GetHlsStreamManifestQuery
        {
            Id = _indexedFileId,
            StreamSessionId = Guid.NewGuid(),
            LadderAll = true
        }, CancellationToken.None);

        var playlist = ((TextHttpContentResult)result).Content;
        playlist.Should().Contain("video/original/index.m3u8");
        playlist.Should().Contain("Remux=1");
        playlist.Should().Contain("video/720p/index.m3u8");
        playlist.Should().Contain("TranscodingVideoCodec=h264");
        CountAudioGroups(playlist).Should().Be(1);
        IndexOfStream(playlist, "video/original/index.m3u8")
            .Should().BeLessThan(IndexOfStream(playlist, "video/1080p/index.m3u8"));
    }

    [Test]
    public async Task Handle_ShouldOfferOnlyTheCopy_WhenTranscodingIsDenied()
    {
        _transcodingPolicy.IsAllowedAsync(_libraryId, Arg.Any<CancellationToken>()).Returns(false);
        var metadataId = await _context.IndexedFiles
            .Where(file => file.Id == _indexedFileId)
            .Select(file => file.FileMetadata!.Id)
            .FirstAsync();
        _context.HlsSegments.Add(new HlsSegment
        {
            IndexedFileId = _indexedFileId,
            FileMetadataId = metadataId,
            Number = 0,
            StartTimestamp = 0,
            Duration = 6000
        });
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(new GetHlsStreamManifestQuery
        {
            Id = _indexedFileId,
            StreamSessionId = Guid.NewGuid(),
            Quality = "720p",
            LadderAll = true,
            SubtitleBurnInStreamIndex = 2,
            TranscodingVideoCodec = "h264"
        }, CancellationToken.None);

        var playlist = ((TextHttpContentResult)result).Content;
        CountStreamInf(playlist).Should().Be(1);
        playlist.Should().Contain("video/original/index.m3u8");
        playlist.Should().NotContain("TranscodingVideoCodec");
        playlist.Should().NotContain("SubtitleBurnInStreamIndex");
    }

    private static int CountStreamInf(string playlist) =>
        System.Text.RegularExpressions.Regex.Matches(playlist, "#EXT-X-STREAM-INF:").Count;

    private static int CountAudioGroups(string playlist) =>
        System.Text.RegularExpressions.Regex.Matches(playlist, "GROUP-ID=\"audio\"").Count;

    private static int IndexOfStream(string playlist, string token) =>
        playlist.IndexOf(token, StringComparison.Ordinal);

    [Test]
    public async Task Handle_ShouldApplyDisplayEncodeCap_WhenOriginalQualityAndDecisionIsCapped()
    {
        var sessionId = Guid.NewGuid();
        _streamTracker.UpdateStreamDecision(sessionId, new StreamDecisionDto
        {
            Mode = PlaybackMode.Transcode,
            Reason = TranscodeReason.VideoCodecNotSupported | TranscodeReason.QualityDownscale,
            StreamVideoCodec = "h264",
            StreamResolution = "1280x720"
        });

        var result = await _handler.Handle(new GetHlsStreamManifestQuery
        {
            Id = _indexedFileId,
            StreamSessionId = sessionId,
            TranscodingVideoCodec = "h264",
            Quality = "original",
            VideoCodecsOnly = true
        }, CancellationToken.None);

        var playlist = ((TextHttpContentResult)result).Content;
        playlist.Should().Contain("video/720p/index.m3u8");
        playlist.Should().Contain("RESOLUTION=1280x720");
        playlist.Should().NotContain("video/original/index.m3u8");
    }

    [Test]
    public async Task Handle_ShouldOmitAudioFromCodecs_WhenVideoCodecsOnly()
    {
        var result = await _handler.Handle(new GetHlsStreamManifestQuery
        {
            Id = _indexedFileId,
            StreamSessionId = Guid.NewGuid(),
            TranscodingVideoCodec = "h264",
            VideoCodecsOnly = true
        }, CancellationToken.None);

        var playlist = ((TextHttpContentResult)result).Content;
        playlist.Should().Contain("CODECS=\"avc1.");
        playlist.Should().NotContain("mp4a.");
    }

    [Test]
    public async Task Handle_ShouldAdvertiseDeliveredChannels_WhenAacEncodeIsCappedByDevice()
    {
        var entity = await _context.IndexedFiles
            .Include(x => x.FileMetadata)
            .FirstAsync(x => x.Id == _indexedFileId);
        var video = (VideoFileMetadata)entity.FileMetadata!;
        await _context.Entry(video).Collection(v => v.AudioTracks).LoadAsync();
        video.AudioTracks.Clear();
        video.AudioTracks.Add(new AudioFileTrack
        {
            Index = 1,
            Codec = "ac3",
            Channels = 6,
            IsDefault = true,
            Language = "fra",
            Name = "FR 5.1"
        });
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(new GetHlsStreamManifestQuery
        {
            Id = _indexedFileId,
            StreamSessionId = Guid.NewGuid(),
            VideoCodecsOnly = true,
            AudioTrackTranscodings = new Dictionary<int, string> { [1] = "aac" },
            MaxAudioChannels = 2
        }, CancellationToken.None);

        var playlist = ((TextHttpContentResult)result).Content;
        playlist.Should().Contain("CHANNELS=\"2\"");
        playlist.Should().NotContain("CHANNELS=\"6\"");
        playlist.Should().Contain("TranscodingAudioCodec=aac");
        playlist.Should().Contain("TranscodingAudioChannels=2");
    }

    [Test]
    public async Task Handle_ShouldForceAacAudioUris_WhenAudioTrackTranscodingsRequestAacForEac3()
    {
        var entity = await _context.IndexedFiles
            .Include(x => x.FileMetadata)
            .FirstAsync(x => x.Id == _indexedFileId);
        var video = (VideoFileMetadata)entity.FileMetadata!;
        await _context.Entry(video).Collection(v => v.AudioTracks).LoadAsync();
        video.AudioTracks.Clear();
        video.AudioTracks.Add(new AudioFileTrack
        {
            Index = 1,
            Codec = "eac3",
            Channels = 6,
            IsDefault = true,
            Language = "fra",
            Name = "FR VFF"
        });
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(new GetHlsStreamManifestQuery
        {
            Id = _indexedFileId,
            StreamSessionId = Guid.NewGuid(),
            TranscodingVideoCodec = "h264",
            Quality = "720p",
            VideoCodecsOnly = true,
            AudioTrackTranscodings = new Dictionary<int, string> { [1] = "aac" }
        }, CancellationToken.None);

        var playlist = ((TextHttpContentResult)result).Content;
        playlist.Should().Contain("TranscodingAudioCodec=aac");
        playlist.Should().Contain("CODECS=\"avc1.");
        // Scope to CODECS: a random StreamSessionId can substring-match "ec-3" (e.g. ...aaec-3...).
        var codecsAttr = playlist.Split('\n')
            .Select(line => line.Trim())
            .First(line => line.Contains("CODECS=", StringComparison.Ordinal));
        codecsAttr.Should().NotContain("ec-3");
    }

    [Test]
    public async Task Handle_ShouldKeepEac3AudioUris_WhenVideoCodecsOnlyAndNoAudioTranscodings()
    {
        var entity = await _context.IndexedFiles
            .Include(x => x.FileMetadata)
            .FirstAsync(x => x.Id == _indexedFileId);
        var video = (VideoFileMetadata)entity.FileMetadata!;
        await _context.Entry(video).Collection(v => v.AudioTracks).LoadAsync();
        video.AudioTracks.Clear();
        video.AudioTracks.Add(new AudioFileTrack
        {
            Index = 1,
            Codec = "eac3",
            Channels = 6,
            IsDefault = true,
            Language = "fra",
            Name = "FR VFF"
        });
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(new GetHlsStreamManifestQuery
        {
            Id = _indexedFileId,
            StreamSessionId = Guid.NewGuid(),
            VideoCodecsOnly = true
        }, CancellationToken.None);

        var playlist = ((TextHttpContentResult)result).Content;
        playlist.Should().NotContain("TranscodingAudioCodec=aac");
        playlist.Should().Contain("audio/1/index.m3u8");
    }

    [TestCase("ac3")]
    [TestCase("eac3")]
    public async Task Handle_ShouldForceAacAudioUris_WhenNativeMasterOmitsAudioTranscodings(string codec)
    {
        // Direct Play -> HLS quality promote on Android: the client builds the master URL
        // itself, with no AudioTrackTranscodings and no VideoCodecsOnly.
        var entity = await _context.IndexedFiles
            .Include(x => x.FileMetadata)
            .FirstAsync(x => x.Id == _indexedFileId);
        var video = (VideoFileMetadata)entity.FileMetadata!;
        await _context.Entry(video).Collection(v => v.AudioTracks).LoadAsync();
        video.AudioTracks.Clear();
        video.AudioTracks.Add(new AudioFileTrack
        {
            Index = 1,
            Codec = codec,
            Channels = 6,
            IsDefault = true,
            Language = "fra",
            Name = "FR VFF"
        });
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(new GetHlsStreamManifestQuery
        {
            Id = _indexedFileId,
            StreamSessionId = Guid.NewGuid(),
            Quality = "720p"
        }, CancellationToken.None);

        var playlist = ((TextHttpContentResult)result).Content;
        playlist.Should().Contain("TranscodingAudioCodec=aac");
    }

    [Test]
    public async Task Handle_ShouldAdvertiseStartOffsetOnMaster_WhenStartSecondsIsSet()
    {
        var result = await _handler.Handle(new GetHlsStreamManifestQuery
        {
            Id = _indexedFileId,
            StreamSessionId = Guid.NewGuid(),
            TranscodingVideoCodec = "h264",
            StartSeconds = 612.5
        }, CancellationToken.None);

        var playlist = ((TextHttpContentResult)result).Content;
        playlist.Should().Contain("#EXT-X-START:TIME-OFFSET=612.500,PRECISE=NO");
        playlist.Should().Contain("startSeconds=612.500");
    }

    [Test]
    public async Task Handle_ShouldReturnAudioMasterPlaylist_WhenAudioFileExists()
    {
        var audioFileId = Guid.NewGuid();
        var audioMetadataId = Guid.NewGuid();
        var audioPath = Path.Combine(Path.GetTempPath(), $"k7-audio-{Guid.NewGuid():N}.mp3");
        await File.WriteAllBytesAsync(audioPath, [0x00]);

        try
        {
            _context.IndexedFiles.Add(new IndexedFile
            {
                Id = audioFileId,
                LibraryId = _libraryId,
                Name = "track",
                Extension = ".mp3",
                Path = audioPath,
                Hash = 2,
                Size = 1,
                FileMetadata = new AudioFileMetadata
                {
                    Id = audioMetadataId,
                    Container = "mp3",
                    Duration = TimeSpan.FromMinutes(3),
                    AudioTrack = new AudioFileTrack
                    {
                        Index = 0,
                        Codec = "mp3",
                        Channels = 2
                    }
                }
            });
            await _context.SaveChangesAsync();

            var result = await _handler.Handle(new GetHlsStreamManifestQuery
            {
                Id = audioFileId,
                StreamSessionId = Guid.NewGuid()
            }, CancellationToken.None);

            var playlist = ((TextHttpContentResult)result).Content;
            playlist.Should().StartWith("#EXTM3U");
            playlist.Should().Contain("#EXT-X-MEDIA:TYPE=AUDIO");
            playlist.Should().NotContain("#EXT-X-STREAM-INF:RESOLUTION");
        }
        finally
        {
            if (File.Exists(audioPath))
                File.Delete(audioPath);
        }
    }
}
