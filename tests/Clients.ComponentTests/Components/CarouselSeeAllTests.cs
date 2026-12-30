using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Requests;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class CarouselSeeAllTests
{
    private static readonly Guid _groupId = Guid.NewGuid();

    [TestCase("/list", 1)]
    [TestCase(null, 0)]
    public void Render_ShouldLinkToTheFullList_WhenThePageGivesOne(string? href, int links)
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddLocalization();
        ctx.Services.AddSingleton(new ThemeService());

        var cut = ctx.Render<Carousel>(p => p.Add(c => c.Title, "Row").Add(c => c.SeeAllHref, href));

        cut.FindAll(".carousel-header__actions a[href='/list']").Should().HaveCount(links);
    }

    [Test]
    public void DiscoveryPreferences_ShouldNotBeTheBuiltInOnes_WhenTheLinkIsShown()
    {
        var preferences = DiscoveryPreferencesRules.Normalize(new DiscoveryPreferencesDto { ShowSeeAll = true });

        preferences.ShowSeeAll.Should().BeTrue();
        DiscoveryPreferencesRules.IsBuiltIn(preferences).Should().BeFalse();
        DiscoveryPreferencesRules.Normalize(null).ShowSeeAll.Should().BeFalse();
    }

    [Test]
    public void BuildRowUrl_ShouldKeepTheOrderAndTheGenreOfTheRow()
    {
        LibraryGroupBrowseNavigationHelper.BuildRowUrl([_groupId], [MediaType.Movie], [MediaOrderingOption.CreatedDesc])
            .Should().Be($"/library-groups/{_groupId}?mediaType=Movie&sort=createdDesc");
        LibraryGroupBrowseNavigationHelper.BuildRowUrl([_groupId], [MediaType.Serie, MediaType.SerieEpisode], [MediaOrderingOption.TitleAsc])
            .Should().Be($"/library-groups/{_groupId}?mediaType=Serie");
        LibraryGroupBrowseNavigationHelper.BuildRowUrl([_groupId], [MediaType.Movie], [MediaOrderingOption.ProviderRatingDesc], "Drama")
            .Should().Contain("sort=ProviderRatingDesc").And.MatchRegex("(filter|genre)=");
    }

    [Test]
    public void BuildRowUrl_ShouldGiveNothing_WhenNoSingleGroupHoldsTheRow()
    {
        LibraryGroupBrowseNavigationHelper.BuildRowUrl([], null, []).Should().BeNull();
        LibraryGroupBrowseNavigationHelper.BuildRowUrl([_groupId, Guid.NewGuid()], null, []).Should().BeNull();
    }
}
