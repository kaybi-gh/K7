using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Pages;
using K7.Server.Domain.Enums;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Pages;

[TestFixture]
public class NotFoundTests
{
    [Test]
    public void Render_ShouldSayThePageDoesNotExist_WhenSignedIn()
    {
        using var ctx = CreateContext(signedIn: true);
        var before = ctx.Services.GetRequiredService<NavigationManager>().Uri;

        var cut = ctx.Render<NotFound>();

        cut.FindAll("[data-testid=not-found]").Should().ContainSingle();
        ctx.Services.GetRequiredService<NavigationManager>().Uri.Should().Be(before);
    }

    [Test]
    public void Render_ShouldLeadToTheWelcomePage_WhenSignedOut()
    {
        using var ctx = CreateContext(signedIn: false);

        ctx.Render<NotFound>();

        ctx.Services.GetRequiredService<NavigationManager>().Uri.Should().Contain("/welcome?returnUrl=");
    }

    private static BunitContext CreateContext(bool signedIn)
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        var auth = ctx.AddAuthorization();
        if (signedIn)
            auth.SetAuthorized("someone");

        var device = Substitute.For<IDeviceService>();
        device.GetClientType().Returns(ClientType.Web);
        ctx.Services.AddSingleton(device);
        ctx.Services.AddSingleton(Substitute.For<ILocalUserService>());

        var localizer = Substitute.For<IStringLocalizer<SharedResource>>();
        localizer[Arg.Any<string>()].Returns(call => new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(localizer);
        return ctx;
    }
}
