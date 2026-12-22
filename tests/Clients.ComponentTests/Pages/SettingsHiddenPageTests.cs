using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Pages;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Pages;

[TestFixture]
public class SettingsHiddenPageTests
{
    [Test]
    public void Unhide_ShouldShowTheTitleAgain_AndTakeItOffTheList()
    {
        var kept = new LiteMovieDto { Id = Guid.NewGuid(), Title = "Alien" };
        var shown = new LiteMovieDto { Id = Guid.NewGuid(), Title = "Inception" };
        var users = Substitute.For<IUserAdminService>();
        users.GetSelfMediaExclusionsAsync(Arg.Any<CancellationToken>()).Returns([shown, kept]);

        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddLocalization();
        ctx.Services.AddSingleton(users);
        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        ctx.Services.AddSingleton(Substitute.For<IK7Snackbar>());
        ctx.Services.AddSingleton(Substitute.For<IFeatureAccessService>());
        ctx.Services.AddSingleton(new MediaCacheStore());

        var cut = ctx.Render<SettingsHiddenPage>();
        cut.FindAll(".hidden-item__title").Select(title => title.TextContent).Should().Equal("Inception", "Alien");

        cut.Find(".hidden-item button").Click();

        users.Received(1).ToggleMediaExclusionAsync(shown.Id, Arg.Any<CancellationToken>());
        cut.FindAll(".hidden-item__title").Select(title => title.TextContent).Should().Equal("Alien");
    }
}
