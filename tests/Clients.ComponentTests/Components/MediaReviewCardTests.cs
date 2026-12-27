using AwesomeAssertions;
using Bunit;
using Bunit.TestDoubles;
using K7.Clients.Shared.UI.Components;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class MediaReviewCardTests
{
    private const string Emoji = "\U0001F62D";
    private const string Comment = "The dragon dies.";

    [Test]
    public void Render_ShouldHideTheTextAndTheEmoji_WhenItMaySpoil()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<MediaReviewCard>(p => p
            .Add(x => x.Rating, 8).Add(x => x.Text, Comment).Add(x => x.Emoji, Emoji).Add(x => x.HidesSpoilers, true));

        cut.Markup.Should().NotContain(Comment).And.NotContain(Emoji);
        cut.FindAll(".media-review-card__text--reveal").Should().ContainSingle();
        cut.HasComponent<Stub<RatingStars>>().Should().BeTrue();
    }

    [Test]
    public void Press_ShouldRevealThenOpen_WhenItMaySpoil()
    {
        using var ctx = CreateContext();
        var opened = 0;
        var cut = ctx.Render<MediaReviewCard>(p => p
            .Add(x => x.Text, Comment).Add(x => x.Emoji, Emoji).Add(x => x.HidesSpoilers, true)
            .Add(x => x.OnActivate, () => opened++));

        cut.Find(".media-review-card__open").Click();

        cut.Markup.Should().Contain(Comment).And.Contain(Emoji);
        opened.Should().Be(0);

        cut.Find(".media-review-card__open").Click();

        opened.Should().Be(1);
    }

    [Test]
    public void Render_ShouldHideNothing_WhenThereIsOnlyARating()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<MediaReviewCard>(p => p.Add(x => x.Rating, 8).Add(x => x.HidesSpoilers, true));

        cut.FindAll(".media-review-card__text--reveal").Should().BeEmpty();
        cut.FindAll(".media-review-card__text--none").Should().ContainSingle();
        cut.FindAll(".media-review-card__open").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldShowTheTitleInPlaceOfTheAuthor_WhenItHasAPicture()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<MediaReviewCard>(p => p
            .Add(x => x.DisplayName, "Camille").Add(x => x.Title, "Sintel").Add(x => x.LeadingContent, "<img>"));

        cut.Find(".media-review-card__title").TextContent.Should().Be("Sintel");
        cut.Markup.Should().NotContain("Camille");
    }

    private static BunitContext CreateContext()
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddLocalization();
        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        ctx.ComponentFactories.AddStub<RatingStars>();
        return ctx;
    }
}
