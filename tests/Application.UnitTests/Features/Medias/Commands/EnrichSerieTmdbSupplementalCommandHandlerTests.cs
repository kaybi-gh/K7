using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Medias.Commands.EnrichSerieTmdbSupplemental;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Metadatas;
using K7.Server.Domain.Entities.Metadatas.External;
using K7.Server.Domain.Entities.Metadatas.PersonRoles;
using K7.Server.Domain.Entities.Ratings;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Interfaces;
using K7.Server.Infrastructure.Database.Context.Data;
using MediatR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Server.Application.UnitTests.Features.Medias.Commands;

[TestFixture]
public class EnrichSerieTmdbSupplementalCommandHandlerTests
{
    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private ServiceProvider _serviceProviderRoot = null!;
    private ISerieMetadataProvider _tmdbProvider = null!;
    private EnrichSerieTmdbSupplementalCommandHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new ApplicationDbContext(options);
        _context.Database.EnsureCreated();

        _tmdbProvider = Substitute.For<ISerieMetadataProvider>();
        _tmdbProvider.ProviderName.Returns("tmdb");

        var services = new ServiceCollection();
        services.AddKeyedSingleton("tmdb", _tmdbProvider);
        _serviceProviderRoot = services.BuildServiceProvider();

        var castService = new SerieSupplementalCastEnrichmentService(
            _context,
            Substitute.For<ISender>(),
            Substitute.For<ITvdbPersonLinkProvider>());

        _handler = new EnrichSerieTmdbSupplementalCommandHandler(
            _context,
            _serviceProviderRoot,
            Substitute.For<ISender>(),
            castService);
    }

    [TearDown]
    public void TearDown()
    {
        _serviceProviderRoot.Dispose();
        _context.Dispose();
        _connection.Dispose();
    }

    [Test]
    public async Task Handle_ShouldApplyEpisodePersonRoles_WhenEpisodeHasNoCast()
    {
        var serie = new Serie { Title = "Cool Show" };
        serie.ExternalIds.Add(new ExternalId { ProviderName = "tmdb", Value = "1396" });

        var season = new SerieSeason { Serie = serie, SeasonNumber = 1, Title = "Season 1" };
        var episode = new SerieEpisode
        {
            Serie = serie,
            Season = season,
            EpisodeNumber = 1,
            Title = "Pilot",
            Overview = "Already enriched"
        };
        episode.ExternalIds.Add(new ExternalId { ProviderName = "tvdb", Value = "ep-1" });
        season.Episodes.Add(episode);
        serie.Seasons.Add(season);

        _context.Medias.Add(serie);
        await _context.SaveChangesAsync();

        _tmdbProvider.FetchSerieMetadataAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<string?>())
            .Returns(new ExternalSerieMetadata { Title = "Cool Show" });

        _tmdbProvider.FetchEpisodeMetadataAsync(
                Arg.Any<string>(),
                1,
                1,
                Arg.Any<string>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<string?>())
            .Returns(new ExternalEpisodeMetadata
            {
                SeasonNumber = 1,
                EpisodeNumber = 1,
                Title = "Pilot",
                PersonRoles =
                [
                    new Actor
                    {
                        CharacterName = "Walter",
                        Order = 0,
                        Person = new Person
                        {
                            Name = "Bryan Cranston",
                            ExternalIds = [new ExternalId { ProviderName = "tmdb", Value = "17419" }]
                        }
                    }
                ]
            });

        await _handler.Handle(new EnrichSerieTmdbSupplementalCommand
        {
            MediaId = serie.Id,
            Language = "fr",
            FallbackLanguage = "en"
        }, CancellationToken.None);

        var refreshed = await _context.Medias.OfType<SerieEpisode>()
            .Include(e => e.PersonRoles)
                .ThenInclude(r => r.Person)
            .SingleAsync(e => e.Id == episode.Id);

        refreshed.PersonRoles.Should().ContainSingle();
        refreshed.PersonRoles.Single().Person.Name.Should().Be("Bryan Cranston");
    }

    [Test]
    public async Task Handle_ShouldNotReplaceEpisodePersonRoles_WhenCastAlreadyPresent()
    {
        var serie = new Serie { Title = "Cool Show" };
        serie.ExternalIds.Add(new ExternalId { ProviderName = "tmdb", Value = "1396" });

        var season = new SerieSeason { Serie = serie, SeasonNumber = 1, Title = "Season 1" };
        var episode = new SerieEpisode
        {
            Serie = serie,
            Season = season,
            EpisodeNumber = 1,
            Title = "Pilot",
            Overview = "Already enriched"
        };
        episode.ExternalIds.Add(new ExternalId { ProviderName = "tvdb", Value = "ep-1" });
        episode.PersonRoles.Add(new Actor
        {
            CharacterName = "Existing",
            Person = new Person
            {
                Name = "Keep Me",
                ExternalIds = [new ExternalId { ProviderName = "tmdb", Value = "1" }]
            }
        });
        episode.Pictures.Add(new MetadataPicture
        {
            Type = MetadataPictureType.Still,
            OriginalRemoteUri = new Uri("https://img.example/still.jpg"),
            OriginalWidth = 1920,
            OriginalHeight = 1080
        });
        episode.Ratings.Add(new MetadataProviderRating
        {
            MetadataProvider = MetadataProvider.TMDb,
            Value = 8,
            MinimumValue = 0,
            MaximumValue = 10,
            RatingCount = 10
        });
        season.Episodes.Add(episode);
        serie.Seasons.Add(season);

        _context.Medias.Add(serie);
        await _context.SaveChangesAsync();

        _tmdbProvider.FetchSerieMetadataAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<string?>())
            .Returns(new ExternalSerieMetadata { Title = "Cool Show" });

        await _handler.Handle(new EnrichSerieTmdbSupplementalCommand
        {
            MediaId = serie.Id,
            Language = "fr",
            FallbackLanguage = "en"
        }, CancellationToken.None);

        var refreshed = await _context.Medias.OfType<SerieEpisode>()
            .Include(e => e.PersonRoles)
                .ThenInclude(r => r.Person)
            .SingleAsync(e => e.Id == episode.Id);

        refreshed.PersonRoles.Should().ContainSingle();
        refreshed.PersonRoles.Single().Person.Name.Should().Be("Keep Me");

        await _tmdbProvider.DidNotReceive().FetchEpisodeMetadataAsync(
            Arg.Any<string>(),
            Arg.Any<int>(),
            Arg.Any<int>(),
            Arg.Any<string>(),
            Arg.Any<CancellationToken>(),
            Arg.Any<string?>());
    }

    [TestCase(true, 3840, false, "https://image.tmdb.org/new.jpg")]
    [TestCase(false, 3840, false, "https://artworks.thetvdb.com/old.jpg")]
    [TestCase(true, 1280, false, "https://artworks.thetvdb.com/old.jpg")]
    [TestCase(true, 3840, true, "https://artworks.thetvdb.com/old.jpg")]
    public async Task Handle_ShouldTakeOnlyTheBackdropOfTmdb_WhenPreferredLargeAndUnlocked(
        bool prefer, int width, bool locked, string expectedBackdrop)
    {
        var serie = new Serie { Title = "One Piece" };
        serie.ExternalIds.Add(new ExternalId { ProviderName = "tmdb", Value = "37854" });
        serie.Pictures.Add(Picture(MetadataPictureType.Backdrop, "https://artworks.thetvdb.com/old.jpg"));
        serie.Pictures.Add(Picture(MetadataPictureType.Poster, "https://artworks.thetvdb.com/poster.jpg"));
        if (locked)
            serie.LockField("Pictures:Backdrop");
        _context.Medias.Add(serie);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
        _tmdbProvider.FetchSerieMetadataAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<string?>())
            .Returns(new ExternalSerieMetadata
            {
                Title = "One Piece",
                Pictures =
                [
                    Picture(MetadataPictureType.Backdrop, "https://image.tmdb.org/new.jpg", width),
                    Picture(MetadataPictureType.Poster, "https://image.tmdb.org/poster.jpg")
                ]
            });

        await _handler.Handle(new EnrichSerieTmdbSupplementalCommand
        {
            MediaId = serie.Id,
            Language = "fr",
            FallbackLanguage = "en",
            PreferTmdbBackdrop = prefer
        }, CancellationToken.None);

        _context.ChangeTracker.Clear();
        var stored = await _context.Medias.OfType<Serie>().Include(s => s.Pictures).SingleAsync(s => s.Id == serie.Id);
        stored.Pictures.Select(p => (p.Type, p.OriginalRemoteUri!.AbsoluteUri)).Should().BeEquivalentTo([
            (MetadataPictureType.Backdrop, expectedBackdrop),
            (MetadataPictureType.Poster, "https://artworks.thetvdb.com/poster.jpg")]);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Handle_ShouldKeepTheTvdbBackdrop_WhenTmdbHasNoneOrDoesNotAnswer(bool answers)
    {
        var serie = new Serie { Title = "One Piece" };
        serie.ExternalIds.Add(new ExternalId { ProviderName = "tmdb", Value = "37854" });
        serie.Pictures.Add(Picture(MetadataPictureType.Backdrop, "https://artworks.thetvdb.com/old.jpg"));
        _context.Medias.Add(serie);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
        _tmdbProvider.FetchSerieMetadataAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<string?>())
            .Returns(_ => answers
                ? Task.FromResult(new ExternalSerieMetadata { Title = "One Piece" })
                : Task.FromException<ExternalSerieMetadata>(new HttpRequestException("TMDb is down")));

        await _handler.Handle(new EnrichSerieTmdbSupplementalCommand
        {
            MediaId = serie.Id,
            Language = "fr",
            FallbackLanguage = "en",
            PreferTmdbBackdrop = true
        }, CancellationToken.None);

        _context.ChangeTracker.Clear();
        var stored = await _context.Medias.OfType<Serie>().Include(s => s.Pictures).SingleAsync(s => s.Id == serie.Id);
        stored.Pictures.Should().ContainSingle()
            .Which.OriginalRemoteUri!.AbsoluteUri.Should().Be("https://artworks.thetvdb.com/old.jpg");
    }

    private static MetadataPicture Picture(MetadataPictureType type, string uri, int? width = null) => new()
    {
        Type = type,
        OriginalRemoteUri = new Uri(uri),
        OriginalWidth = width
    };

    [TestCase(null)]
    [TestCase("tt5332206")]
    public async Task Handle_ShouldKeepTheTmdbNumber_WhenTheSerieHasNoValidTmdbId(string? storedTmdbId)
    {
        var serie = new Serie { Title = "Signal" };
        serie.ExternalIds.Add(new ExternalId { ProviderName = "tvdb", Value = "305167" });
        serie.ExternalIds.Add(new ExternalId { ProviderName = "imdb", Value = "tt5332206" });
        if (storedTmdbId is not null)
            serie.ExternalIds.Add(new ExternalId { ProviderName = "tmdb", Value = storedTmdbId });
        _context.Medias.Add(serie);
        await _context.SaveChangesAsync();
        _tmdbProvider.FetchSerieMetadataAsync(
                "tt5332206",
                Arg.Any<string>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<string?>())
            .Returns(new ExternalSerieMetadata
            {
                Title = "Signal",
                ExternalIds = [new ExternalId { ProviderName = "tmdb", Value = "64840" }]
            });

        await _handler.Handle(new EnrichSerieTmdbSupplementalCommand { MediaId = serie.Id, Language = "fr", FallbackLanguage = "en" }, CancellationToken.None);

        var stored = await _context.ExternalIds.AsNoTracking()
            .Where(e => e.MediaId == serie.Id && e.ProviderName == "tmdb")
            .Select(e => e.Value)
            .ToListAsync();
        stored.Should().Equal("64840");
    }

    [Test]
    public async Task Handle_ShouldLeaveTheTmdbId_WhenTheIdsAreLocked()
    {
        var serie = new Serie { Title = "Signal" };
        serie.ExternalIds.Add(new ExternalId { ProviderName = "imdb", Value = "tt5332206" });
        serie.LockField(nameof(Serie.ExternalIds));
        _context.Medias.Add(serie);
        await _context.SaveChangesAsync();
        _tmdbProvider.FetchSerieMetadataAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<string?>())
            .Returns(new ExternalSerieMetadata
            {
                Title = "Signal",
                ExternalIds = [new ExternalId { ProviderName = "tmdb", Value = "64840" }]
            });

        await _handler.Handle(new EnrichSerieTmdbSupplementalCommand { MediaId = serie.Id, Language = "fr", FallbackLanguage = "en" }, CancellationToken.None);

        (await _context.ExternalIds.AnyAsync(e => e.MediaId == serie.Id && e.ProviderName == "tmdb")).Should().BeFalse();
    }
}
