using K7.Server.Application.Features.Medias.Services.MusicIdentification;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Interfaces;
using K7.Server.Domain.Models;
using K7.Server.Infrastructure.Database.Context.Data;
using K7.Shared.Dtos.Entities.Metadatas;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.UnitTests.Features.Medias.Services.MusicIdentification;

[TestFixture]
public class MusicAlbumSearchResultScorerTests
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
    private IMusicAlbumCandidateProvider _provider = null!;
    private ServiceProvider _services = null!;
    private MusicAlbumSearchResultScorer _sut = null!;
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
            MetadataFallbackLanguage = "en"
        });
        _context.SaveChanges();

        _provider = Substitute.For<IMusicAlbumCandidateProvider>();
        _provider.GetCandidateTracksAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns([]);
        var services = new ServiceCollection();
        services.AddKeyedSingleton("musicbrainz", _provider);
        _services = services.BuildServiceProvider();

        var tagReader = Substitute.For<IAudioTagReader>();
        tagReader.ReadTags(Arg.Any<string>(), Arg.Any<bool>()).Returns((AudioTagData?)null);

        _sut = new MusicAlbumSearchResultScorer(
            _context,
            tagReader,
            _services,
            Substitute.For<ILogger<MusicAlbumSearchResultScorer>>());
    }

    [TearDown]
    public void TearDown()
    {
        _services.Dispose();
        _context.Dispose();
        _connection.Dispose();
    }

    [Test]
    public async Task ScoreAsync_ShouldPutTheAlbumWithTheSameTracksFirst_WhenNamesAreIdentical()
    {
        var albumId = await AddAlbumAsync();
        ReturnTracks("release-wrong", _otherTracks);
        ReturnTracks("release-right", _tracks);

        var scored = await _sut.ScoreAsync(albumId, [Result("rg-wrong", "release-wrong"), Result("rg-right", "release-right")]);

        scored.Select(r => r.ExternalId).Should().Equal("rg-right", "rg-wrong");
        scored[0].MatchScore.Should().BeGreaterThan(0.8);
        scored[0].TrackCount.Should().Be(4);
        scored[1].MatchScore.Should().BeLessThan(scored[0].MatchScore!.Value);
    }

    [Test]
    public async Task ScoreAsync_ShouldLeaveResultUnscoredAndAfterScoredOnes_WhenTracklistIsUnavailable()
    {
        var albumId = await AddAlbumAsync();
        ReturnTracks("release-right", _tracks);
        _provider.GetCandidateTracksAsync("release-broken", Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<MusicAlbumCandidateTrack>>(_ => throw new HttpRequestException("503"));

        var scored = await _sut.ScoreAsync(
            albumId,
            [Result("rg-broken", "release-broken"), Result("rg-lookup", releaseId: null), Result("rg-right", "release-right")]);

        scored.Select(r => r.ExternalId).Should().Equal("rg-right", "rg-broken", "rg-lookup");
        scored[1].MatchScore.Should().BeNull();
        scored[2].MatchScore.Should().BeNull();
    }

    [Test]
    public async Task ScoreAsync_ShouldFetchAtMostTheCap_WhenSearchReturnsManyResults()
    {
        var albumId = await AddAlbumAsync();
        var results = Enumerable.Range(1, 10).Select(i => Result($"rg-{i}", $"release-{i}")).ToList();

        await _sut.ScoreAsync(albumId, results);

        await _provider.Received(MusicAlbumSearchResultScorer.MaxScoredResults)
            .GetCandidateTracksAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ScoreAsync_ShouldReturnResultsUnchanged_WhenAlbumHasNoLocalFile()
    {
        var album = new MusicAlbum { Title = "Remote Only" };
        _context.Medias.Add(album);
        await _context.SaveChangesAsync();
        IReadOnlyList<MetadataSearchResult> results = [Result("rg-1", "release-1")];

        var scored = await _sut.ScoreAsync(album.Id, results);

        scored.Should().BeSameAs(results);
        await _provider.DidNotReceiveWithAnyArgs().GetCandidateTracksAsync(default!, default);
    }

    private void ReturnTracks(string releaseId, (string Title, int Seconds)[] tracks) =>
        _provider.GetCandidateTracksAsync(releaseId, Arg.Any<CancellationToken>())
            .Returns(tracks
                .Select((t, i) => new MusicAlbumCandidateTrack
                {
                    Title = t.Title,
                    DiscNumber = 1,
                    TrackNumber = i + 1,
                    Duration = TimeSpan.FromSeconds(t.Seconds)
                })
                .ToList());

    private static MetadataSearchResult Result(string externalId, string? releaseId) => new()
    {
        Provider = "musicbrainz",
        ExternalId = externalId,
        Title = "Birdy - Fire Within",
        ReleaseTitle = "Fire Within",
        ArtistName = "Birdy",
        ReleaseId = releaseId
    };

    private async Task<Guid> AddAlbumAsync()
    {
        var artist = new MusicArtist { Title = "Birdy", SortTitle = "Birdy" };
        var album = new MusicAlbum { Title = "Fire Within", Artist = artist };
        _context.Medias.AddRange(artist, album);
        for (var i = 0; i < _tracks.Length; i++)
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
            _context.IndexedFiles.Add(new IndexedFile
            {
                Id = Guid.NewGuid(),
                LibraryId = _libraryId,
                Path = $"/music/Birdy/Fire Within/{i + 1:00} - {_tracks[i].Title}.flac",
                ParentDirectory = "Fire Within",
                Name = $"{i + 1:00} - {_tracks[i].Title}.flac",
                Extension = ".flac",
                Hash = (uint)(i + 1),
                Size = 1,
                Media = track,
                Identification = new MediaIdentification(_tracks[i].Title) { AlbumName = "Fire Within", ArtistName = "Birdy" }
            });
        }

        await _context.SaveChangesAsync();
        return album.Id;
    }
}
