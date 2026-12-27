using K7.Clients.ComponentTests.Discovery;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class EpisodeListItemTests
{
    [Test]
    public void Render_ShouldShowWhatTheEpisodeIs()
    {
        using var ctx = CreateContext();

        var cut = Render(ctx, Episode() with { UserState = new UserMediaStateDto { IsCompleted = true } });

        cut.Find(".episode-row__number").TextContent.Should().Be("3");
        cut.Find(".episode-row__title").TextContent.Should().Be("3. The River");
        cut.Find(".episode-row__synopsis").TextContent.Should().Be("They reach the river.");
        cut.Find(".episode-row__duration").TextContent.Should().Be("47min");
        cut.Find("a.episode-row__link").GetAttribute("href").Should().Be("/series/1/seasons/1/episodes/3");
        cut.FindAll(".media-list-row__watched").Should().ContainSingle();
    }

    [Test]
    public void Number_ShouldPlayTheEpisode_WhenClicked()
    {
        using var ctx = CreateContext();
        LiteSerieEpisodeDto? played = null;
        var episode = Episode();

        var cut = Render(ctx, episode, e => played = e);
        cut.Find(".episode-row__lead").Click();

        played.Should().Be(episode);
    }

    [Test]
    public void Number_ShouldNotPlay_WhenTheEpisodeHasNoFile()
    {
        using var ctx = CreateContext();

        var cut = Render(ctx, Episode() with { IndexedFileId = null });

        cut.Find(".episode-row__lead").HasAttribute("disabled").Should().BeTrue();
        cut.Find(".episode-row").ClassList.Should().Contain("episode-row--unavailable");
    }

    [TestCase(false, null, 0, 0)]
    [TestCase(true, null, 1, 0)]
    [TestCase(true, 8, 1, 1)]
    public void Stars_ShouldStayOnTheLine_OnlyWhenRated(bool rateable, int? rating, int stars, int kept)
    {
        using var ctx = CreateContext();

        var cut = Render(ctx, Episode() with { UserRating = rating }, rateable: rateable);

        cut.FindAll(".media-list-row__rating").Should().HaveCount(stars);
        cut.FindAll(".media-list-row__rating--set").Should().HaveCount(kept);
    }

    private static BunitContext CreateContext()
    {
        var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());
        ctx.Services.AddSingleton(Substitute.For<IMediaService>());
        ctx.Services.AddSingleton(new MediaCacheStore());
        ctx.Services.AddSingleton(Substitute.For<ILocalUserService>());
        ctx.Services.AddSingleton(Substitute.For<IUserRatingSync>());
        ctx.Services.AddSingleton(Substitute.For<IPlaybackJournal>());
        ctx.Services.AddSingleton(Substitute.For<IConnectivityService>());
        ctx.Services.AddSingleton(Substitute.For<IRatingService>());
        return ctx;
    }

    private static IRenderedComponent<EpisodeListItem> Render(
        BunitContext ctx, LiteSerieEpisodeDto episode, Action<LiteSerieEpisodeDto>? onPlay = null, bool rateable = false) =>
        ctx.Render<EpisodeListItem>(p => p
            .Add(x => x.Episode, episode)
            .Add(x => x.Href, "/series/1/seasons/1/episodes/3")
            .Add(x => x.Rateable, rateable)
            .Add(x => x.OnPlay, EventCallback.Factory.Create<LiteSerieEpisodeDto>(ctx, onPlay ?? (_ => { }))));

    private static LiteSerieEpisodeDto Episode() => new()
    {
        Id = Guid.NewGuid(),
        Title = "The River",
        EpisodeNumber = 3,
        SeasonNumber = 1,
        Runtime = 47,
        Overview = "They reach the river.",
        IndexedFileId = Guid.NewGuid()
    };
}
