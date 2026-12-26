using K7.Server.Application.Common;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.IndexedFiles.Queries.GetStreamUri;
using K7.Server.Application.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Devices;
using K7.Server.Domain.Entities.Metadatas.Files;
using K7.Server.Domain.Entities.Metadatas.Files.Tracks;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.Database.Context.Data;
using K7.Shared.Enums;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OperatingSystem = K7.Server.Domain.Enums.OperatingSystem;

namespace K7.Server.Application.UnitTests.Common;

[TestFixture]
public class VideoTranscodingPolicyTests
{
    private const int BitmapSubtitle = 2;

    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private IUser _user = null!;
    private IIdentityService _identity = null!;
    private BoundedMemoryCache _cache = null!;
    private Guid _libraryId;
    private Guid _userId;

    [SetUp]
    public async Task SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();
        _context = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options);
        await _context.Database.EnsureCreatedAsync();

        _libraryId = Guid.NewGuid();
        _userId = Guid.NewGuid();
        var groupId = Guid.NewGuid();
        _context.LibraryGroups.Add(new LibraryGroup { Id = groupId, Title = "Movies", MediaType = LibraryMediaType.Movie });
        _context.Libraries.Add(new Library
        {
            Id = _libraryId,
            LibraryGroupId = groupId,
            Title = "Movies",
            MediaType = LibraryMediaType.Movie,
            RootPath = "/media",
            MetadataProviderName = "tmdb",
            MetadataLanguage = "fr",
            MetadataFallbackLanguage = "en"
        });
        _context.Users.Add(new User { Id = _userId, IdentityUserId = "identity" });
        await _context.SaveChangesAsync();

        _user = Substitute.For<IUser>();
        _user.GetIdAsync(Arg.Any<CancellationToken>()).Returns(_userId);
        _identity = Substitute.For<IIdentityService>();
        _identity.GetRolesAsync("identity").Returns([Roles.User]);
        _cache = new BoundedMemoryCache();
    }

    [TearDown]
    public async Task TearDown()
    {
        _cache.Dispose();
        await _context.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private VideoTranscodingPolicy CreatePolicy() => new(_context, _user, _identity, _cache);

    [Test]
    public async Task IsAllowedAsync_ShouldBeTrue_ByDefault() =>
        (await CreatePolicy().IsAllowedAsync(_libraryId)).Should().BeTrue();

    [Test]
    public async Task IsAllowedAsync_ShouldBeFalse_WhenLibraryTurnsItOff()
    {
        await _context.Libraries.ExecuteUpdateAsync(s => s.SetProperty(l => l.TranscodingEnabled, false));

        (await CreatePolicy().IsAllowedAsync(_libraryId)).Should().BeFalse();
    }

    [Test]
    public async Task IsAllowedAsync_ShouldBeFalse_WhenAccountHasNoRight()
    {
        await DenyUserAsync();

        (await CreatePolicy().IsAllowedAsync(_libraryId)).Should().BeFalse();
    }

    [TestCase(Roles.Guest)]
    [TestCase(Roles.ShareVisitor)]
    public async Task IsAllowedAsync_ShouldBeTrue_WhenGuestOrShareVisitor(string role)
    {
        _identity.GetRolesAsync("identity").Returns([role]);

        (await CreatePolicy().IsAllowedAsync(_libraryId)).Should().BeTrue();
    }

    [Test]
    public async Task IsAllowedAsync_ShouldFollowOnlyTheLibrary_WhenNoAccount()
    {
        _user.GetIdAsync(Arg.Any<CancellationToken>()).Returns((Guid?)null);

        (await CreatePolicy().IsAllowedAsync(_libraryId)).Should().BeTrue();
    }

    [Test]
    public void Negotiate_ShouldThrow_WhenCodecNeedsAnEncodeAndPolicyDenies()
    {
        var act = () => Negotiate("hevc", ClientType.Web, allowed: false);

        act.Should().Throw<VideoTranscodingDisabledException>();
    }

    [Test]
    public void Negotiate_ShouldEncode_WhenPolicyAllows()
    {
        var result = Negotiate("hevc", ClientType.Web, allowed: true);

        result.Decision.Mode.Should().Be(PlaybackMode.Transcode);
        result.Uri.VideoTranscodingAllowed.Should().BeTrue();
    }

    [Test]
    public void Negotiate_ShouldKeepTransmuxAndAudioConversion_WhenPolicyDenies()
    {
        var result = Negotiate("h264", ClientType.Web, allowed: false, audioCodec: "dts");

        result.Decision.Mode.Should().Be(PlaybackMode.Transmux);
        result.Decision.StreamAudioCodec.Should().Be("aac");
        result.Uri.VideoTranscodingAllowed.Should().BeFalse();
    }

    [Test]
    public void Negotiate_ShouldDropBurnedInSubtitle_WhenVideoPlaysWithoutIt()
    {
        var result = Negotiate("h264", ClientType.Web, allowed: false, subtitle: BitmapSubtitle);

        result.Decision.Mode.Should().Be(PlaybackMode.Transmux);
        result.SubtitleTrackIndex.Should().BeNull();
    }

    [Test]
    public void Negotiate_ShouldAskToWait_WhenOnlyTheSegmentsAreMissing()
    {
        var act = () => Negotiate("h264", ClientType.Web, allowed: false, segments: false);

        act.Should().Throw<MediaNotReadyException>();
    }

    private async Task DenyUserAsync()
    {
        _context.UserCapabilityOverrides.Add(new UserCapabilityOverride
        {
            UserId = _userId,
            Capability = Capability.CanTranscode,
            Enabled = false
        });
        await _context.SaveChangesAsync();
    }

    private static (K7.Shared.Dtos.IndexedFileStreamUri Uri, K7.Shared.Dtos.StreamDecisionDto Decision, int? SubtitleTrackIndex) Negotiate(
        string videoCodec,
        ClientType clientType,
        bool allowed,
        string audioCodec = "aac",
        int? subtitle = null,
        bool segments = true)
    {
        var metadata = new VideoFileMetadata
        {
            Container = "matroska",
            VideoBitrate = 5_000_000,
            VideoResolution = VideoResolutionIdentifier._1080p,
            Duration = TimeSpan.FromHours(2),
            VideoTracks = [new VideoFileTrack { Index = 0, Codec = videoCodec, Width = 1920, Height = 1080, Profile = "high", Level = 40 }],
            AudioTracks = [new AudioFileTrack { Index = 1, Codec = audioCodec, Channels = 2, IsDefault = true }],
            SubtitleTracks = [new SubtitleFileTrack { Index = BitmapSubtitle, Codec = "hdmv_pgs_subtitle", IsTextBased = false }]
        };
        var file = new IndexedFile
        {
            Id = Guid.NewGuid(),
            LibraryId = Guid.NewGuid(),
            Name = "movie",
            Extension = ".mkv",
            Path = "/media/movie.mkv",
            Hash = 1,
            Size = 1,
            FileMetadata = metadata
        };
        var device = new Device
        {
            ClientType = clientType,
            OperatingSystem = OperatingSystem.Unknown,
            PlaybackCapabilities = new DevicePlaybackCapabilities
            {
                SupportedMediaFormatIds = ["audio-mp4-aac", "video-mp4-aac-h264"]
            }
        };
        var query = new GetStreamUriQuery { Id = file.Id, StreamSessionId = Guid.NewGuid(), AudioTrackIndex = 1 };

        return VideoTranscodingPolicy.Negotiate(device, file, metadata, query, segments, subtitle, allowed);
    }
}
