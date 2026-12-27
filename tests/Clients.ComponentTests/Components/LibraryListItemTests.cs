using K7.Clients.ComponentTests.Discovery;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Components;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class LibraryListItemTests
{
    [Test]
    public void Render_ShouldNameTheSeriesAndTheEpisode_WhenItIsAnEpisode()
    {
        using var ctx = CreateContext();

        var cut = Render(ctx, new LiteSerieEpisodeDto
        {
            Id = Guid.NewGuid(),
            Title = "Pilot",
            SerieId = Guid.NewGuid(),
            SerieTitle = "Lost",
            SeasonNumber = 1,
            EpisodeNumber = 2,
            SerieSeasonCount = 1,
            Duration = 125
        });

        cut.Find(".library-list-item-title").TextContent.Should().Be("Pilot");
        cut.Find(".library-list-item-secondary").TextContent.Should().Be("Lost, S1 E2");
        cut.Find(".media-list-row__duration").TextContent.Should().Be("2:05");
    }

    [Test]
    public void Render_ShouldKeepTheStarsInSight_OnlyWhenRated()
    {
        using var ctx = CreateContext();
        var movie = new LiteMovieDto { Id = Guid.NewGuid(), Title = "Sintel" };

        Render(ctx, movie).FindAll(".media-list-row__rating--set").Should().BeEmpty();
        Render(ctx, movie with { UserRating = 8 }).FindAll(".media-list-row__rating--set").Should().ContainSingle();
    }

    [Test]
    public void Render_ShouldNotMarkATrackAsWatched()
    {
        using var ctx = CreateContext();
        var state = new UserMediaStateDto { IsCompleted = true };

        Render(ctx, new LiteMusicTrackDto { Id = Guid.NewGuid(), Title = "Aria", UserState = state })
            .FindAll(".media-list-row__watched").Should().BeEmpty();
        Render(ctx, new LiteMovieDto { Id = Guid.NewGuid(), Title = "Sintel", UserState = state })
            .FindAll(".media-list-row__watched").Should().ContainSingle();
    }

    private static IRenderedComponent<LibraryListItem> Render(BunitContext ctx, LiteMediaDto item) =>
        ctx.Render<LibraryListItem>(parameters => parameters.Add(line => line.Item, item));

    private static BunitContext CreateContext()
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        ctx.Services.AddSingleton(Substitute.For<IUserRatingSync>());
        ctx.Services.AddSingleton(typeof(IStringLocalizer<>), typeof(EchoLocalizer<>));
        ctx.ComponentFactories.AddStub<RatingStars>();
        return ctx;
    }
}
