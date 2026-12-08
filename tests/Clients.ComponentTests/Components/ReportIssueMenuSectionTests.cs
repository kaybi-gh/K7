using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Server.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class ReportIssueMenuSectionTests
{
    private static BunitContext CreateContext(bool canReport)
    {
        var ctx = new BunitContext();

        var access = Substitute.For<IMediaIssueAccess>();
        access.CanReportAsync(Arg.Any<CancellationToken>()).Returns(canReport);
        ctx.Services.AddSingleton(access);
        ctx.Services.AddSingleton(Substitute.For<IK7DialogService>());

        var localizer = Substitute.For<IStringLocalizer<ReportIssueMenuSection>>();
        localizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(localizer);
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        return ctx;
    }

    private static IRenderedComponent<ReportIssueMenuSection> Render(BunitContext ctx, Guid mediaId, MediaType mediaType = MediaType.Movie) =>
        ctx.Render<ReportIssueMenuSection>(parameters => parameters
            .Add(p => p.MediaId, mediaId)
            .Add(p => p.MediaType, mediaType)
            .Add(p => p.MediaTitle, "Dune"));

    [Test]
    public void Render_ShouldShowTheEntry_WhenTheUserCanReport()
    {
        using var ctx = CreateContext(canReport: true);

        var cut = Render(ctx, Guid.NewGuid());

        cut.Markup.Should().Contain("ReportProblem");
    }

    [Test]
    public void Render_ShouldShowNothing_WhenTheUserCannotReport()
    {
        using var ctx = CreateContext(canReport: false);

        var cut = Render(ctx, Guid.NewGuid());

        cut.Markup.Trim().Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldShowNothing_WhenTheMediaIdIsEmpty()
    {
        using var ctx = CreateContext(canReport: true);

        var cut = Render(ctx, Guid.Empty);

        cut.Markup.Trim().Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldShowNothing_ForAKindOfMediaThatCannotBeReported()
    {
        using var ctx = CreateContext(canReport: true);

        var cut = Render(ctx, Guid.NewGuid(), (MediaType)0);

        cut.Markup.Trim().Should().BeEmpty();
    }

    [Test]
    public void Click_ShouldOpenTheDialog_WithTheMedia()
    {
        using var ctx = CreateContext(canReport: true);
        var dialogs = ctx.Services.GetRequiredService<IK7DialogService>();
        var mediaId = Guid.NewGuid();
        var cut = Render(ctx, mediaId, MediaType.SerieEpisode);

        cut.Find("button").Click();

        dialogs.Received(1).ShowAsync<K7.Clients.Shared.UI.Components.Dialogs.ReportMediaIssueDialog>(
            "DialogTitleFor",
            Arg.Is<K7.Clients.Shared.Models.K7DialogParameters?>(p => p != null),
            Arg.Any<K7.Clients.Shared.Models.K7DialogOptions?>());
    }
}
