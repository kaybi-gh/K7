using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.BackgroundTasks.Commands.CreateBackgroundTask;
using K7.Server.Application.Features.Medias.Commands.RepairMediaTmdbIds;
using K7.Server.Application.Services;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.Database.Context.Data;
using MediatR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.Medias.Commands;

[TestFixture]
public class RepairMediaTmdbIdsCommandHandlerTests
{
    private static readonly RepairMediaTmdbIdsCommand Command = new(PauseMilliseconds: 0);

    private SqliteConnection _connection = null!;
    private DbContextOptions<ApplicationDbContext> _options = null!;
    private ApplicationDbContext _context = null!;
    private ITmdbIdFinder _finder = null!;
    private RepairMediaTmdbIdsCommandHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options;
        _context = new ApplicationDbContext(_options);
        _context.Database.EnsureCreated();

        _finder = Substitute.For<ITmdbIdFinder>();
        _handler = new RepairMediaTmdbIdsCommandHandler(
            _context,
            _finder,
            NullLogger<RepairMediaTmdbIdsCommandHandler>.Instance);
    }

    [TearDown]
    public void TearDown()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    [Test]
    public async Task Handle_ShouldPutTheTmdbNumber_WhenTheSerieHoldsItsImdbIdAsTmdbId()
    {
        var serie = await SeedSerieAsync(("tvdb", "305167"), ("imdb", "tt5332206"), ("tmdb", "tt5332206"));
        _finder.FindAsync(MediaType.Serie, "imdb", "tt5332206", Arg.Any<CancellationToken>()).Returns("64840");

        var repaired = await _handler.Handle(Command, CancellationToken.None);

        repaired.Should().Be(1);
        (await IdsOfAsync(serie.Id)).Should().BeEquivalentTo(
            [("tvdb", "305167"), ("imdb", "tt5332206"), ("tmdb", "64840")]);
    }

    [Test]
    public async Task Handle_ShouldUseTheTvdbId_WhenTmdbKnowsNoTitleForTheImdbId()
    {
        var serie = await SeedSerieAsync(("tvdb", "305167"), ("imdb", "tt0000001"), ("tmdb", "tt0000001"));
        _finder.FindAsync(MediaType.Serie, "tvdb", "305167", Arg.Any<CancellationToken>()).Returns("64840");

        await _handler.Handle(Command, CancellationToken.None);

        (await IdsOfAsync(serie.Id)).Should().Contain(("tmdb", "64840"));
    }

    [Test]
    public async Task Handle_ShouldReadTheWrongValueAsAnImdbId_WhenTheSerieHasNoOtherId()
    {
        var serie = await SeedSerieAsync(("tmdb", "tt5332206"));
        _finder.FindAsync(MediaType.Serie, "imdb", "tt5332206", Arg.Any<CancellationToken>()).Returns("64840");

        await _handler.Handle(Command, CancellationToken.None);

        (await IdsOfAsync(serie.Id)).Should().BeEquivalentTo([("tmdb", "64840")]);
    }

    [Test]
    public async Task Handle_ShouldPutTheTmdbNumber_WhenTheMovieHoldsItsImdbIdAsTmdbId()
    {
        var movie = new Movie { Title = "The Matrix" };
        movie.ExternalIds.Add(new ExternalId { ProviderName = "tmdb", Value = "tt0133093" });
        _context.Medias.Add(movie);
        await _context.SaveChangesAsync();
        _finder.FindAsync(MediaType.Movie, "imdb", "tt0133093", Arg.Any<CancellationToken>()).Returns("603");

        await _handler.Handle(Command, CancellationToken.None);

        (await IdsOfAsync(movie.Id)).Should().BeEquivalentTo([("tmdb", "603")]);
    }

    [Test]
    public async Task Handle_ShouldDropTheWrongId_WhenTmdbKnowsNoTitleForAnyId()
    {
        var serie = await SeedSerieAsync(("imdb", "tt5332206"), ("tmdb", "tt5332206"));

        var repaired = await _handler.Handle(Command, CancellationToken.None);

        repaired.Should().Be(1);
        (await IdsOfAsync(serie.Id)).Should().BeEquivalentTo([("imdb", "tt5332206")]);
    }

    [Test]
    public async Task Handle_ShouldKeepTheWrongId_WhenTmdbCannotBeAsked()
    {
        var serie = await SeedSerieAsync(("imdb", "tt5332206"), ("tmdb", "tt5332206"));
        _finder.FindAsync(Arg.Any<MediaType>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<string?>(new HttpRequestException("down")));

        var repaired = await _handler.Handle(Command, CancellationToken.None);

        repaired.Should().Be(0);
        (await IdsOfAsync(serie.Id)).Should().Contain(("tmdb", "tt5332206"));
    }

    [Test]
    public async Task Handle_ShouldLeaveTheWrongId_WhenAnotherSerieHoldsTheTmdbNumber()
    {
        await SeedSerieAsync(("tmdb", "64840"));
        var serie = await SeedSerieAsync(("imdb", "tt5332206"), ("tmdb", "tt5332206"));
        _finder.FindAsync(MediaType.Serie, "imdb", "tt5332206", Arg.Any<CancellationToken>()).Returns("64840");

        var repaired = await _handler.Handle(Command, CancellationToken.None);

        repaired.Should().Be(0);
        (await IdsOfAsync(serie.Id)).Should().Contain(("tmdb", "tt5332206"));
        (await _context.Medias.OfType<Serie>().CountAsync()).Should().Be(2);
    }

    [Test]
    public async Task Handle_ShouldLeaveTheIds_WhenTheyAreLocked()
    {
        var serie = await SeedSerieAsync(("imdb", "tt5332206"), ("tmdb", "tt5332206"));
        var tracked = await _context.Medias.SingleAsync(m => m.Id == serie.Id);
        tracked.LockField(nameof(BaseMedia.ExternalIds));
        await _context.SaveChangesAsync();

        await _handler.Handle(Command, CancellationToken.None);

        (await IdsOfAsync(serie.Id)).Should().Contain(("tmdb", "tt5332206"));
        await _finder.DidNotReceiveWithAnyArgs().FindAsync(default, default!, default!, default);
    }

    [Test]
    public async Task Handle_ShouldDropTheWrongIdOfAnEpisode_WithoutAskingTmdb()
    {
        var serie = await SeedSerieAsync(("tmdb", "64840"));
        var season = new SerieSeason { SerieId = serie.Id, SeasonNumber = 1, Title = "Season 1" };
        var episode = new SerieEpisode { SerieId = serie.Id, Season = season, EpisodeNumber = 1, Title = "Pilot" };
        episode.ExternalIds.Add(new ExternalId { ProviderName = "tmdb", Value = "tt5332207" });
        episode.ExternalIds.Add(new ExternalId { ProviderName = "imdb", Value = "tt5332207" });
        _context.Medias.AddRange(season, episode);
        await _context.SaveChangesAsync();

        var repaired = await _handler.Handle(Command, CancellationToken.None);

        repaired.Should().Be(1);
        (await IdsOfAsync(episode.Id)).Should().BeEquivalentTo([("imdb", "tt5332207")]);
        await _finder.DidNotReceiveWithAnyArgs().FindAsync(default, default!, default!, default);
    }

    [Test]
    public async Task Handle_ShouldDoNothing_WhenEveryTmdbIdIsANumber()
    {
        await SeedSerieAsync(("tvdb", "305167"), ("imdb", "tt5332206"), ("tmdb", "64840"));

        var repaired = await _handler.Handle(Command, CancellationToken.None);

        repaired.Should().Be(0);
        (await RepairMediaTmdbIdsCommandHandler.AnyToRepairAsync(_context)).Should().BeFalse();
        await _finder.DidNotReceiveWithAnyArgs().FindAsync(default, default!, default!, default);
    }

    [Test]
    public async Task Handle_ShouldFindNothingMoreToDo_WhenRunAgain()
    {
        await SeedSerieAsync(("imdb", "tt5332206"), ("tmdb", "tt5332206"));
        _finder.FindAsync(MediaType.Serie, "imdb", "tt5332206", Arg.Any<CancellationToken>()).Returns("64840");
        await _handler.Handle(Command, CancellationToken.None);
        _finder.ClearReceivedCalls();

        var repaired = await _handler.Handle(Command, CancellationToken.None);

        repaired.Should().Be(0);
        await _finder.DidNotReceiveWithAnyArgs().FindAsync(default, default!, default!, default);
    }

    [Test]
    public async Task QueueIfNeeded_ShouldQueueTheRepair_OnlyWhenAnIdIsWrong()
    {
        var sender = Substitute.For<ISender>();
        var services = new ServiceCollection();
        services.AddScoped(_ => new ApplicationDbContext(_options));
        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddSingleton(sender);
        await using var provider = services.BuildServiceProvider();
        var scopeFactory = provider.GetRequiredService<IServiceScopeFactory>();

        await SeedSerieAsync(("tmdb", "64840"));
        (await MediaTmdbIdRepairService.QueueIfNeededAsync(scopeFactory, NullLogger.Instance)).Should().BeFalse();

        await SeedSerieAsync(("tmdb", "tt5332206"));
        (await MediaTmdbIdRepairService.QueueIfNeededAsync(scopeFactory, NullLogger.Instance)).Should().BeTrue();

        await sender.Received(1).Send(
            Arg.Is<CreateBackgroundTaskCommand>(c => c.Request is RepairMediaTmdbIdsCommand
                && c.Lane == BackgroundTaskLane.Metadata
                && c.MetadataProviderName == "tmdb"),
            Arg.Any<CancellationToken>());
    }

    private async Task<Serie> SeedSerieAsync(params (string ProviderName, string Value)[] ids)
    {
        var serie = new Serie { Title = "Signal" };
        foreach (var (providerName, value) in ids)
            serie.ExternalIds.Add(new ExternalId { ProviderName = providerName, Value = value });
        _context.Medias.Add(serie);
        await _context.SaveChangesAsync();
        return serie;
    }

    private async Task<List<(string ProviderName, string Value)>> IdsOfAsync(Guid mediaId)
    {
        var ids = await _context.ExternalIds.AsNoTracking()
            .Where(e => e.MediaId == mediaId)
            .Select(e => new { e.ProviderName, e.Value })
            .ToListAsync();
        return ids.Select(e => (e.ProviderName, e.Value)).ToList();
    }
}
