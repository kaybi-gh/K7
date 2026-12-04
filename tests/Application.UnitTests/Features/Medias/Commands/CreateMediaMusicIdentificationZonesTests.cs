using K7.Server.Application.Common.Configuration;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.BackgroundTasks.Commands.CreateBackgroundTask;
using K7.Server.Application.Features.Medias.Commands.CreateMedia;
using K7.Server.Application.Features.Medias.Commands.RefreshMediaMetadatas;
using K7.Server.Application.Features.Medias.Services;
using K7.Server.Application.Features.Medias.Services.MusicIdentification;
using K7.Server.Application.Services;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Metadatas.External;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Interfaces;
using K7.Server.Domain.Models;
using K7.Server.Infrastructure.Database.Context.Data;
using MediatR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace K7.Server.Application.UnitTests.Features.Medias.Commands;

/// <summary>
/// Album creation with a provider that lists candidates: what each confidence zone leaves on the album.
/// </summary>
[TestFixture]
public class CreateMediaMusicIdentificationZonesTests
{
    private static readonly (string Title, int Seconds)[] _tracks =
    [
        ("Wings", 252),
        ("Heart of Gold", 215),
        ("Light Me Up", 255),
        ("Words as Weapons", 239)
    ];

    private static readonly (string Title, int Seconds)[] _otherTracks =
    [
        ("A Kind of Magic", 264),
        ("Under Pressure", 248),
        ("Radio Ga Ga", 349),
        ("I Want It All", 241)
    ];

    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private ServiceProvider _serviceProviderRoot = null!;
    private ISender _sender = null!;
    private IMusicAlbumCandidateProvider _candidateProvider = null!;
    private IAudioTagReader _tagReader = null!;
    private CreateMediaCommandHandler _handler = null!;
    private Guid _libraryId;

    [SetUp]
    public void SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _context = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();

        var groupId = Guid.NewGuid();
        _libraryId = Guid.NewGuid();
        _context.LibraryGroups.Add(new LibraryGroup { Id = groupId, Title = "Music", MediaType = LibraryMediaType.Music });
        _context.Libraries.Add(new Library
        {
            Id = _libraryId,
            LibraryGroupId = groupId,
            Title = "Music",
            MediaType = LibraryMediaType.Music,
            RootPath = "/music",
            MetadataProviderName = "musicbrainz",
            MetadataLanguage = "en",
            MetadataFallbackLanguage = "en",
            MusicAudioAnalysisEnabled = false
        });
        _context.SaveChanges();

        _candidateProvider = Substitute.For<IMusicAlbumCandidateProvider>();
        _candidateProvider.ProviderName.Returns("musicbrainz");
        _candidateProvider.SearchAlbumCandidatesAsync(Arg.Any<MusicAlbumSearchQuery>(), Arg.Any<CancellationToken>())
            .Returns([]);
        _candidateProvider
            .SearchAlbumCandidatesByTrackAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns([]);
        _candidateProvider.GetCandidateTracksAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns([]);

        var services = new ServiceCollection();
        services.AddKeyedSingleton("musicbrainz", Substitute.For<IMetadataProvider<ExternalMusicAlbumMetadata>>());
        services.AddKeyedSingleton("musicbrainz", _candidateProvider);
        _serviceProviderRoot = services.BuildServiceProvider();

        _sender = Substitute.For<ISender>();
        _sender.Send(Arg.Any<CreateBackgroundTaskCommand>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Guid.NewGuid()));

        _tagReader = Substitute.For<IAudioTagReader>();
        _tagReader.ReadTags(Arg.Any<string>(), Arg.Any<bool>()).Returns((AudioTagData?)null);

        _handler = new CreateMediaCommandHandler(
            _context,
            _sender,
            _serviceProviderRoot,
            _tagReader,
            Options.Create(new PathsConfiguration { Metadatas = Path.GetTempPath() }),
            Substitute.For<IMediaMetadataTagSyncService>(),
            new MediaIdentityLookupService(_context),
            new MediaIdentityLock(),
            new MediaLibraryAvailabilityService(
                _context,
                Substitute.For<IMediaQueryCacheInvalidator>(),
                Substitute.For<ILogger<MediaLibraryAvailabilityService>>()),
            new SerieMetadataIdentityService(
                Enumerable.Empty<ISearchableMetadataProvider>(),
                _serviceProviderRoot,
                Substitute.For<ILogger<SerieMetadataIdentityService>>()),
            new MusicMetadataIdentityService(
                _serviceProviderRoot,
                Substitute.For<ILogger<MusicMetadataIdentityService>>()),
            Substitute.For<IMusicIntelligenceCatalogReconciler>(),
            new PlaybackBookmarkService(_context, NullLogger<PlaybackBookmarkService>.Instance),
            Substitute.For<ILogger<CreateMediaCommandHandler>>());
    }

    [TearDown]
    public void TearDown()
    {
        _context.Dispose();
        _connection.Dispose();
        _serviceProviderRoot.Dispose();
    }

    [Test]
    public async Task Handle_ShouldStampHighConfidence_WhenTracklistConfirmsTheCandidate()
    {
        var fileIds = await AddAlbumFilesAsync("Birdy", "Fire Within", _tracks);
        ReturnCandidate("Fire Within", "Birdy", _tracks);

        var albumId = await CreateAsync(fileIds);

        var album = await LoadAlbumAsync(albumId);
        album.IdentificationConfidence.Should().Be(MusicIdentificationConfidence.High);
        album.IdentificationSource.Should().Be(MusicIdentificationSource.TagSearch);
        album.IdentificationReviewReason.Should().BeNull();
        album.IdentificationCandidates.Should().BeNull();
        album.ExternalIds.Should().Contain(e => e.ProviderName == "musicbrainz" && e.Value == "rg-1");
        QueuedRefreshes().Should().Contain(r => r.MediaId == albumId && r.MetadataProviderExternalId == "rg-1");
    }

    [Test]
    public async Task Handle_ShouldStampMediumAndQueueReview_WhenTracklistOnlyPartlyConfirms()
    {
        var fileIds = await AddAlbumFilesAsync("Birdy", "Fire Within", _tracks);
        ReturnCandidate("Fire Within", "Birdy", [_tracks[0], _tracks[1], ("Something Else", 100), ("Another One", 90)]);

        var albumId = await CreateAsync(fileIds);

        var album = await LoadAlbumAsync(albumId);
        album.IdentificationConfidence.Should().Be(MusicIdentificationConfidence.Medium);
        album.AllowsOnlyLightEnrichment.Should().BeTrue();
        album.IdentificationReviewReason.Should().Be(MusicIdentificationReviewReason.UnconfirmedMatch);
        MusicAlbumCandidateSummarySerializer.Deserialize(album.IdentificationCandidates)
            .Should().ContainSingle().Which.ExternalId.Should().Be("rg-1");
        album.ExternalIds.Should().Contain(e => e.ProviderName == "musicbrainz" && e.Value == "rg-1");
    }

    [Test]
    public async Task Handle_ShouldKeepAlbumLocal_WhenTracklistCannotBeFetched()
    {
        // Right names, tracklist unavailable: names alone must not attach a provider id.
        var fileIds = await AddAlbumFilesAsync("Birdy", "Fire Within", _tracks);
        ReturnCandidate("Fire Within", "Birdy", tracks: null);

        var albumId = await CreateAsync(fileIds);

        var album = await LoadAlbumAsync(albumId);
        album.IdentificationConfidence.Should().Be(MusicIdentificationConfidence.Low);
        album.IdentificationReviewReason.Should().Be(MusicIdentificationReviewReason.AmbiguousMatch);
        album.ExternalIds.Should().NotContain(e => e.ProviderName == "musicbrainz");
        MusicAlbumCandidateSummarySerializer.Deserialize(album.IdentificationCandidates)
            .Should().ContainSingle().Which.ExternalId.Should().Be("rg-1");
    }

    [Test]
    public async Task Handle_ShouldNotCreditPlaceholderArtist_WhenTrackArtistTagIsJunk()
    {
        var fileIds = await AddAlbumFilesAsync(
            "Portishead",
            "Dummy",
            _tracks,
            (_, tags) => tags with { Album = "Unknown Album", AlbumArtists = [], Artists = ["Unknown Artist"] });

        await CreateAsync(fileIds);

        var artists = await _context.Medias.OfType<MusicArtist>().Select(a => a.Title).ToListAsync();
        artists.Should().NotContain("Unknown Artist");
        artists.Should().Contain("Portishead");
    }

    [Test]
    public async Task Handle_ShouldKeepAlbumLocal_WhenTracksContradictTheCandidate()
    {
        var fileIds = await AddAlbumFilesAsync("Birdy", "Fire Within", _tracks);
        ReturnCandidate("Fire Within", "Birdy", _otherTracks);

        var albumId = await CreateAsync(fileIds);

        var album = await LoadAlbumAsync(albumId);
        album.Title.Should().Be("Fire Within");
        album.Artist!.Title.Should().Be("Birdy");
        album.IdentificationConfidence.Should().Be(MusicIdentificationConfidence.Low);
        album.IdentificationSource.Should().Be(MusicIdentificationSource.None);
        album.IdentificationReviewReason.Should().Be(MusicIdentificationReviewReason.AmbiguousMatch);
        MusicAlbumCandidateSummarySerializer.Deserialize(album.IdentificationCandidates).Should().ContainSingle();
        album.ExternalIds.Should().NotContain(e => e.ProviderName == "musicbrainz");
        QueuedRefreshes().Should().NotContain(r => r.MetadataProviderExternalId == "rg-1");
    }

    [Test]
    public async Task Handle_ShouldQueueReviewWithNoMatch_WhenProviderKnowsNothing()
    {
        var fileIds = await AddAlbumFilesAsync("Birdy", "Fire Within", _tracks);

        var albumId = await CreateAsync(fileIds);

        var album = await LoadAlbumAsync(albumId);
        album.IdentificationConfidence.Should().Be(MusicIdentificationConfidence.None);
        album.IdentificationReviewReason.Should().Be(MusicIdentificationReviewReason.NoMatch);
        album.ExternalIds.Should().NotContain(e => e.ProviderName == "musicbrainz");
        (await _context.Medias.OfType<MusicTrack>().CountAsync(t => t.AlbumId == albumId)).Should().Be(_tracks.Length);
    }

    [Test]
    public async Task Handle_ShouldNameAlbumFromMajority_WhenFirstFileHasAnOddTag()
    {
        var fileIds = await AddAlbumFilesAsync(
            "Birdy",
            "Fire Within",
            _tracks,
            (index, tags) => index == 0
                ? tags with { Album = "Fire Within (promo rip)", AlbumArtists = [], Artists = ["Birdy feat. Rhodes"] }
                : tags);

        var albumId = await CreateAsync(fileIds);

        var album = await LoadAlbumAsync(albumId);
        album.Title.Should().Be("Fire Within");
        album.Artist!.Title.Should().Be("Birdy");
        (await _context.Medias.OfType<MusicAlbum>().CountAsync()).Should().Be(1);
    }

    [Test]
    public async Task Handle_ShouldReuseFolderAlbum_WhenLaterFileNamesAnotherArtist()
    {
        var firstIds = await AddAlbumFilesAsync("Birdy", "Fire Within", _tracks.Take(2).ToArray());
        var albumId = await CreateAsync(firstIds);

        var lateId = Guid.NewGuid();
        var latePath = "/music/Birdy/Fire Within/03 - Light Me Up.flac";
        _tagReader.ReadTags(latePath, Arg.Any<bool>()).Returns(new AudioTagData
        {
            Title = "Light Me Up",
            Album = "Fire Within",
            Artists = ["Someone Else"],
            TrackNumber = 3
        });
        _context.IndexedFiles.Add(IndexedFile(lateId, latePath, "Light Me Up", "Fire Within", "Someone Else", 3));
        await _context.SaveChangesAsync();

        var secondAlbumId = await CreateAsync([lateId]);

        secondAlbumId.Should().Be(albumId);
        (await _context.Medias.OfType<MusicAlbum>().CountAsync()).Should().Be(1);
    }

    [Test]
    public async Task Handle_ShouldUseFileNameTitle_WhenTitleTagIsAPlaceholder()
    {
        var fileIds = await AddAlbumFilesAsync(
            "Portishead",
            "Dummy",
            _tracks,
            (index, tags) => tags with { Title = $"Track {index + 1:00}" });

        var albumId = await CreateAsync(fileIds);

        var titles = await _context.Medias.OfType<MusicTrack>()
            .Where(t => t.AlbumId == albumId)
            .Select(t => t.Title)
            .ToListAsync();
        titles.Should().BeEquivalentTo(_tracks.Select(t => t.Title));
    }

    [Test]
    public async Task Handle_ShouldDropEarlierGuess_WhenRematchNoLongerFindsTheAlbum()
    {
        var (album, formerMap) = await AddGuessedAlbumAsync("rg-guess");
        ReturnCandidate("Fire Within", "Birdy", _otherTracks);

        var albumId = await CreateAsync(formerMap.Keys.ToList(), formerMap);

        albumId.Should().Be(album.Id);
        var saved = await LoadAlbumAsync(albumId);
        saved.IdentificationConfidence.Should().Be(MusicIdentificationConfidence.Low);
        saved.ExternalIds.Should().NotContain(e => e.ProviderName == "musicbrainz" || e.ProviderName == "musicbrainz-release");
        QueuedRefreshes().Should().NotContain(r => r.MediaId == albumId);
    }

    [Test]
    public async Task Handle_ShouldDeleteFileLessTracksOfTheGuess_WhenRematchNoLongerFindsTheAlbum()
    {
        var (album, formerMap) = await AddGuessedAlbumAsync("rg-guess");
        _context.Medias.Add(new MusicTrack { Title = "Bonus", SortTitle = "Bonus", Album = album, DiscNumber = 2, TrackNumber = 1 });
        await _context.SaveChangesAsync();
        ReturnCandidate("Fire Within", "Birdy", _otherTracks);

        var albumId = await CreateAsync(formerMap.Keys.ToList(), formerMap);

        var titles = await _context.Medias.OfType<MusicTrack>()
            .Where(t => t.AlbumId == albumId)
            .Select(t => t.Title)
            .ToListAsync();
        titles.Should().BeEquivalentTo(_tracks.Select(t => t.Title));
    }

    [Test]
    public async Task Handle_ShouldDropEarlierEdition_WhenRematchLeavesTheEditionOpen()
    {
        var (_, formerMap) = await AddGuessedAlbumAsync("rg-1");
        ReturnCandidate("Fire Within", "Birdy", [.. _tracks, ("Bonus One", 200), ("Bonus Two", 210)]);

        var albumId = await CreateAsync(formerMap.Keys.ToList(), formerMap);

        var saved = await LoadAlbumAsync(albumId);
        saved.ExternalIds.Where(e => e.ProviderName == "musicbrainz").Select(e => e.Value).Should().Equal("rg-1");
        saved.ExternalIds.Should().NotContain(e => e.ProviderName == "musicbrainz-release");
    }

    [Test]
    public async Task Handle_ShouldKeepEarlierEdition_WhenRematchConfirmsIt()
    {
        var (_, formerMap) = await AddGuessedAlbumAsync("rg-1");
        ReturnCandidate("Fire Within", "Birdy", _tracks);

        var albumId = await CreateAsync(formerMap.Keys.ToList(), formerMap);

        var saved = await LoadAlbumAsync(albumId);
        saved.ExternalIds.Should().Contain(e => e.ProviderName == "musicbrainz-release");
    }

    [Test]
    public async Task Handle_ShouldKeepEarlierIdentity_WhenRematchHitsAProviderFailure()
    {
        var (album, formerMap) = await AddGuessedAlbumAsync("rg-guess");
        _candidateProvider.SearchAlbumCandidatesAsync(Arg.Any<MusicAlbumSearchQuery>(), Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<MusicAlbumCandidate>>(_ => throw new HttpRequestException("503"));

        var albumId = await CreateAsync(formerMap.Keys.ToList(), formerMap);

        var saved = await LoadAlbumAsync(albumId);
        saved.IdentificationConfidence.Should().Be(MusicIdentificationConfidence.Medium);
        saved.ExternalIds.Where(e => e.ProviderName == "musicbrainz").Select(e => e.Value).Should().Equal("rg-guess");
    }

    [Test]
    public async Task Handle_ShouldCleanPlaceholderArtistAndLinkAlbumArtist_WhenAlbumIsRematched()
    {
        var (album, formerMap) = await AddGuessedAlbumAsync("rg-guess", withAlbumArtist: false, withPlaceholderCredit: true);

        var albumId = await CreateAsync(formerMap.Keys.ToList(), formerMap);

        var saved = await LoadAlbumAsync(albumId);
        saved.Artist!.Title.Should().Be("Birdy");
        var tracks = await _context.Medias.OfType<MusicTrack>()
            .Include(t => t.Artist)
            .Include(t => t.ArtistCredits).ThenInclude(c => c.MusicArtist)
            .Where(t => t.AlbumId == albumId)
            .ToListAsync();
        tracks.SelectMany(t => t.ArtistCredits).Select(c => c.MusicArtist.Title).Should().NotContain("Unknown Artist");
        tracks.Should().OnlyContain(t => t.Artist != null && t.Artist.Title == "Birdy");
    }

    [Test]
    public async Task Handle_ShouldNotSearchAgain_WhenAdministratorKeptTheAlbumLocal()
    {
        var (album, formerMap) = await AddSettledAlbumAsync(MusicIdentificationSource.Local, externalId: null);
        ReturnCandidate("Fire Within", "Birdy", _tracks);

        var albumId = await CreateAsync(formerMap.Keys.ToList(), formerMap);

        albumId.Should().Be(album.Id);
        var saved = await LoadAlbumAsync(albumId);
        saved.IdentificationSource.Should().Be(MusicIdentificationSource.Local);
        saved.ExternalIds.Should().NotContain(e => e.ProviderName == "musicbrainz");
        await _candidateProvider.DidNotReceiveWithAnyArgs().SearchAlbumCandidatesAsync(default!, default);
    }

    [Test]
    public async Task Handle_ShouldKeepManualChoice_WhenLibraryIsRematched()
    {
        var (album, formerMap) = await AddSettledAlbumAsync(MusicIdentificationSource.Manual, "rg-picked");
        ReturnCandidate("Fire Within", "Birdy", _tracks);

        var albumId = await CreateAsync(formerMap.Keys.ToList(), formerMap);

        albumId.Should().Be(album.Id);
        var saved = await LoadAlbumAsync(albumId);
        saved.IdentificationSource.Should().Be(MusicIdentificationSource.Manual);
        saved.IdentificationConfidence.Should().Be(MusicIdentificationConfidence.High);
        saved.ExternalIds.Where(e => e.ProviderName == "musicbrainz").Select(e => e.Value)
            .Should().Equal("rg-picked");
        await _candidateProvider.DidNotReceiveWithAnyArgs().SearchAlbumCandidatesAsync(default!, default);
        QueuedRefreshes().Should().Contain(r => r.MediaId == albumId && r.MetadataProviderExternalId == "rg-picked");
    }

    private void ReturnCandidate(string title, string artist, IReadOnlyList<(string Title, int Seconds)>? tracks)
    {
        _candidateProvider.SearchAlbumCandidatesAsync(Arg.Any<MusicAlbumSearchQuery>(), Arg.Any<CancellationToken>())
            .Returns(
            [
                new MusicAlbumCandidate
                {
                    ExternalId = "rg-1",
                    ReleaseId = "release-1",
                    Title = title,
                    ArtistName = artist,
                    ArtistExternalId = "artist-1"
                }
            ]);

        if (tracks is null)
            return;

        _candidateProvider.GetCandidateTracksAsync("release-1", Arg.Any<CancellationToken>())
            .Returns(tracks
                .Select((t, i) => new MusicAlbumCandidateTrack
                {
                    Title = t.Title,
                    DiscNumber = 1,
                    TrackNumber = i + 1,
                    Duration = TimeSpan.FromSeconds(t.Seconds)
                })
                .ToList());
    }

    private async Task<List<Guid>> AddAlbumFilesAsync(
        string artist,
        string album,
        IReadOnlyList<(string Title, int Seconds)> tracks,
        Func<int, AudioTagData, AudioTagData>? alterTags = null)
    {
        var ids = new List<Guid>();
        for (var i = 0; i < tracks.Count; i++)
        {
            var (title, seconds) = tracks[i];
            var id = Guid.NewGuid();
            var path = $"/music/{artist}/{album}/{i + 1:00} - {title}.flac";
            var tags = new AudioTagData
            {
                Title = title,
                Album = album,
                AlbumArtists = [artist],
                Artists = [artist],
                TrackNumber = i + 1,
                Duration = TimeSpan.FromSeconds(seconds)
            };
            _tagReader.ReadTags(path, Arg.Any<bool>()).Returns(alterTags?.Invoke(i, tags) ?? tags);
            _context.IndexedFiles.Add(IndexedFile(id, path, title, album, artist, i + 1));
            ids.Add(id);
        }

        await _context.SaveChangesAsync();
        return ids;
    }

    private async Task<(MusicAlbum Album, Dictionary<Guid, Guid> FormerMap)> AddSettledAlbumAsync(
        MusicIdentificationSource source,
        string? externalId)
    {
        var artist = new MusicArtist { Title = "Birdy", SortTitle = "Birdy" };
        var album = new MusicAlbum
        {
            Title = "Fire Within",
            Artist = artist,
            IdentificationSource = source,
            IdentificationConfidence = source is MusicIdentificationSource.Manual
                ? MusicIdentificationConfidence.High
                : MusicIdentificationConfidence.None
        };
        if (externalId is not null)
            album.ExternalIds.Add(new ExternalId { ProviderName = "musicbrainz", Value = externalId });
        _context.Medias.AddRange(artist, album);

        var formerMap = new Dictionary<Guid, Guid>();
        var fileIds = await AddAlbumFilesAsync("Birdy", "Fire Within", _tracks);
        for (var i = 0; i < fileIds.Count; i++)
        {
            var track = new MusicTrack
            {
                Title = _tracks[i].Title,
                SortTitle = _tracks[i].Title,
                Album = album,
                Artist = artist,
                TrackNumber = i + 1
            };
            _context.Medias.Add(track);
            formerMap[fileIds[i]] = track.Id;
        }

        await _context.SaveChangesAsync();
        return (album, formerMap);
    }

    /// <summary>
    /// Album left by an earlier automatic pass: a medium guess with its provider ids.
    /// </summary>
    private async Task<(MusicAlbum Album, Dictionary<Guid, Guid> FormerMap)> AddGuessedAlbumAsync(
        string externalId,
        bool withAlbumArtist = true,
        bool withPlaceholderCredit = false)
    {
        var artist = new MusicArtist { Title = "Birdy", SortTitle = "Birdy" };
        var placeholder = new MusicArtist { Title = "Unknown Artist", SortTitle = "Unknown Artist" };
        var album = new MusicAlbum
        {
            Title = "Fire Within",
            Artist = withAlbumArtist ? artist : null,
            IdentificationSource = MusicIdentificationSource.TagSearch,
            IdentificationConfidence = MusicIdentificationConfidence.Medium,
            IdentificationReviewReason = MusicIdentificationReviewReason.UnconfirmedMatch
        };
        album.ExternalIds.Add(new ExternalId { ProviderName = "musicbrainz", Value = externalId });
        album.ExternalIds.Add(new ExternalId { ProviderName = "musicbrainz-release", Value = "release-guess" });
        _context.Medias.AddRange(artist, album);
        if (withPlaceholderCredit)
            _context.Medias.Add(placeholder);

        var formerMap = new Dictionary<Guid, Guid>();
        var fileIds = await AddAlbumFilesAsync("Birdy", "Fire Within", _tracks);
        for (var i = 0; i < fileIds.Count; i++)
        {
            var track = new MusicTrack
            {
                Title = _tracks[i].Title,
                SortTitle = _tracks[i].Title,
                Album = album,
                Artist = withPlaceholderCredit ? placeholder : artist,
                TrackNumber = i + 1
            };
            if (withPlaceholderCredit)
                track.ArtistCredits.Add(new MusicArtistCredit { MusicArtist = placeholder, Media = track, IsGuest = true, Order = 0 });
            _context.Medias.Add(track);
            formerMap[fileIds[i]] = track.Id;
        }

        await _context.SaveChangesAsync();
        return (album, formerMap);
    }

    private Task<Guid> CreateAsync(IList<Guid> fileIds, Dictionary<Guid, Guid>? formerMap = null) =>
        _handler.Handle(
            new CreateMediaCommand
            {
                MediaType = MediaType.MusicAlbum,
                LibraryId = _libraryId,
                IndexedFileIds = fileIds,
                FormerMediaIdsByIndexedFileId = formerMap
            },
            CancellationToken.None);

    private async Task<MusicAlbum> LoadAlbumAsync(Guid albumId)
    {
        _context.ChangeTracker.Clear();
        return await _context.Medias.OfType<MusicAlbum>()
            .Include(a => a.ExternalIds)
            .Include(a => a.Artist)
            .SingleAsync(a => a.Id == albumId);
    }

    private List<RefreshMediaMetadatasCommand> QueuedRefreshes() =>
        _sender.ReceivedCalls()
            .Select(c => c.GetArguments().ElementAtOrDefault(0))
            .OfType<CreateBackgroundTaskCommand>()
            .Select(c => c.Request)
            .OfType<RefreshMediaMetadatasCommand>()
            .ToList();

    private IndexedFile IndexedFile(Guid id, string path, string title, string album, string artist, int trackNumber) =>
        new()
        {
            Id = id,
            LibraryId = _libraryId,
            Path = path,
            ParentDirectory = album,
            Name = Path.GetFileName(path),
            Extension = ".flac",
            Hash = 1,
            Size = 1,
            MediaId = null,
            Identification = new MediaIdentification(title)
            {
                Title = title,
                AlbumName = album,
                ArtistName = artist,
                TrackNumber = trackNumber
            }
        };
}
