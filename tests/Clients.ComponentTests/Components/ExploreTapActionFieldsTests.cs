using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Components;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class ExploreTapActionFieldsTests
{
    [Test]
    public void Change_ShouldOnlySaveTheCategoriesThatDifferFromTheServer()
    {
        var movies = Group("Movies");
        var shows = Group("Shows");
        var empty = Group("Empty");
        var preferences = Substitute.For<IUserPreferencesService>();
        preferences.GetEffectiveGeneralPreferencesAsync(Arg.Any<CancellationToken>()).Returns(new GeneralPreferencesDto());
        var libraries = Substitute.For<ILibraryService>();
        libraries.GetLibraryGroupsAsync(Arg.Any<CancellationToken>()).Returns([movies, shows, empty]);
        libraries.GetLibrariesAsync(Arg.Any<CancellationToken>()).Returns([Library(movies), Library(shows)]);

        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddLocalization();
        ctx.Services.AddSingleton(preferences);
        ctx.Services.AddSingleton(libraries);
        ctx.Services.AddSingleton(Substitute.For<IK7Snackbar>());

        var cut = ctx.Render<ExploreTapActionFields>();
        cut.FindAll(".k7-setting-row").Should().HaveCount(2);

        cut.FindAll(".k7-button-group")[0].QuerySelectorAll("button")[1].Click();

        cut.WaitForAssertion(() => preferences.Received(1).UpdateUserGeneralPreferencesAsync(
            Arg.Is<GeneralPreferencesDto>(saved => saved.ExploreTapActions.Count == 1
                && saved.ExploreTapActions[movies.Id] == ExploreTapAction.Browse),
            Arg.Any<CancellationToken>()), TimeSpan.FromSeconds(5));
    }

    private static LibraryGroupDto Group(string title) => new() { Id = Guid.NewGuid(), Title = title, MediaType = LibraryMediaType.Movie, ExploreTapAction = ExploreTapAction.Suggestions };

    private static LibraryDto Library(LibraryGroupDto group) => new()
    {
        Id = Guid.NewGuid(),
        Title = group.Title,
        LibraryGroupId = group.Id,
        MediaType = group.MediaType,
        MetadataProviderName = "",
        MetadataLanguage = "",
        MetadataFallbackLanguage = ""
    };
}
