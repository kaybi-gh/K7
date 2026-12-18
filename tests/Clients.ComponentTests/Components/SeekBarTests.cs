using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Components.Players;
using K7.Server.Domain.Enums;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class SeekBarTests
{
    [Test]
    public void Focus_ShouldShowSelectHint_WhenBarSharesItsLine()
    {
        using var ctx = CreateContext();
        var cut = ctx.Render<SeekBar>();

        cut.Find(".seekbar-container").Focus();

        cut.Find(".seekbar-hint").TextContent.Should().Contain("KeyEnter").And.Contain("SeekHintNavigate");
    }

    [Test]
    public void Focus_ShouldShowArrowsHint_WhenBarIsAloneOnItsLine()
    {
        using var ctx = CreateContext();
        var cut = ctx.Render<SeekBar>(p => p.Add(c => c.ArrowsMoveCursor, true));

        cut.Find(".seekbar-container").Focus();

        cut.Find(".seekbar-hint").TextContent.Should().Contain("SeekHintNavigate").And.NotContain("KeyEnter");
    }

    [Test]
    public void OnEditCancelSoft_ShouldRestoreSelectHint_WhenBarKeepsTheFocus()
    {
        using var ctx = CreateContext();
        var cut = ctx.Render<SeekBar>();
        cut.Find(".seekbar-container").Focus();

        cut.InvokeAsync(cut.Instance.OnEditStart);
        cut.Find(".seekbar-hint").TextContent.Should()
            .Contain("SeekHintNavigate").And.Contain("SeekHintPlayHere").And.Contain("SeekHintCancel");
        cut.FindAll(".seekbar-hint-arrows kbd").Should().HaveCount(2);

        cut.InvokeAsync(cut.Instance.OnEditCancelSoft);
        cut.Find(".seekbar-hint").TextContent.Should().Contain("KeyEnter").And.Contain("SeekHintNavigate")
            .And.NotContain("SeekHintPlayHere");
    }

    private static BunitContext CreateContext()
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var player = Substitute.For<IPlayerService>();
        player.Duration.Returns(1200);
        player.CurrentTime.Returns(300);
        ctx.Services.AddSingleton(player);

        var device = Substitute.For<IDeviceService>();
        device.CachedDeviceType.Returns(DeviceType.Desktop);
        ctx.Services.AddSingleton(device);

        var localizer = Substitute.For<IStringLocalizer<SharedResource>>();
        localizer[Arg.Any<string>()].Returns(call => new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(localizer);

        return ctx;
    }
}
