using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Components;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Federation.Social;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class SocialUserProfileViewTests
{
    private static readonly Guid _ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid _personId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid _actorId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
    private static readonly Guid _movieGroupId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private static readonly Guid _artistId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");

    [Test]
    public void Render_ShouldLinkPeopleAndStudios_ButNotGenresNorDecades()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<SocialUserProfileView>(p => p.Add(x => x.LoadProfileAsync, _ => Task.FromResult<SocialUserProfileDto?>(Profile())));

        var links = cut.FindAll("a.taste-domain__link").Select(a => a.GetAttribute("href")).ToList();
        links.Should().Contain($"/persons/{_personId}");
        links.Should().ContainSingle(href => href!.Contains(_movieGroupId.ToString()));
        links.Should().Contain($"/persons/{_actorId}");
        links.Should().Contain($"/music/artists/{_artistId}");
        links.Should().HaveCount(4);
        cut.FindAll(".taste-domain__genre a").Should().BeEmpty();
        cut.FindAll(".taste-domain__fact").Should().HaveCount(4);
    }

    [Test]
    public void Render_ShouldShowVideoThenMusic_EachWithItsOwnGenresAndBasis()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<SocialUserProfileView>(p => p.Add(x => x.LoadProfileAsync, _ => Task.FromResult<SocialUserProfileDto?>(Profile())));

        var domains = cut.FindAll(".taste-domain");
        domains.Should().HaveCount(2);
        domains[0].QuerySelector(".taste-domain__title")!.TextContent.Should().Contain("TasteVideo");
        domains[0].QuerySelector(".taste-domain__basis")!.TextContent.Should().Be("TasteVideoBasis");
        domains[0].QuerySelectorAll(".taste-domain__fact").Should().HaveCount(3);
        domains[0].TextContent.Should().Contain("Heist").And.NotContain("Jazz");
        domains[1].QuerySelector(".taste-domain__title")!.TextContent.Should().Contain("TasteMusic");
        domains[1].QuerySelector(".taste-domain__basis")!.TextContent.Should().Be("TasteMusicBasis");
        domains[1].QuerySelectorAll(".taste-domain__fact").Should().HaveCount(1);
        domains[1].TextContent.Should().Contain("Jazz").And.NotContain("Heist");
    }

    [Test]
    public void Render_ShouldShowOnlyTheVideoDomain_WhenNoMusicWasPlayed()
    {
        using var ctx = CreateContext();
        var profile = Profile();
        profile = profile with
        {
            TasteProfile = profile.TasteProfile! with
            {
                Affinities = profile.TasteProfile.Affinities.Where(a => a.Domain == TasteDomain.Video).ToList()
            }
        };

        var cut = ctx.Render<SocialUserProfileView>(p => p.Add(x => x.LoadProfileAsync, _ => Task.FromResult<SocialUserProfileDto?>(profile)));

        cut.FindAll(".taste-domain").Should().ContainSingle();
        cut.Markup.Should().NotContain("TasteMusic");
    }

    [TestCase(1, 1, 5, "TasteVideoBasisOne", "TasteMusicBasisOne")]
    [TestCase(4, 3, 1, "TasteVideoBasis", "TasteMusicBasisAlbums")]
    [TestCase(4, 3, 0, "TasteVideoBasis", "TasteMusicBasisAlbums")]
    [TestCase(4, 3, 2, "TasteVideoBasis", "TasteMusicBasis")]
    public void Render_ShouldWordTheBasisOnTheSample(int videoTitles, int albums, int plays, string videoKey, string musicKey)
    {
        using var ctx = CreateContext();
        var profile = Profile();
        profile = profile with
        {
            TasteProfile = profile.TasteProfile! with { VideoSampleSize = videoTitles, MusicSampleSize = albums, MusicPlayCount = plays }
        };

        var cut = ctx.Render<SocialUserProfileView>(p => p.Add(x => x.LoadProfileAsync, _ => Task.FromResult<SocialUserProfileDto?>(profile)));

        cut.FindAll(".taste-domain__basis").Select(e => e.TextContent).Should().Equal(videoKey, musicKey);
    }

    [Test]
    public void Render_ShouldSizeTheGenresOnTheScore_AndSayHowManyTitles()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<SocialUserProfileView>(p => p.Add(x => x.LoadProfileAsync, _ => Task.FromResult<SocialUserProfileDto?>(Profile())));

        var genres = cut.FindAll(".taste-domain__bar")[0].Children;
        genres.Select(g => g.GetAttribute("style")).Should().Equal("flex-grow: 1", "flex-grow: 0.35");
        genres[0].TextContent.Should().Contain("Heist").And.Contain("TasteItemCount");
        cut.FindAll(".taste-domain__others").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldKeepFiveGenresAndThreeNames_AndNameTheOtherGenres()
    {
        using var ctx = CreateContext();
        var profile = Profile();
        profile = profile with
        {
            TasteProfile = profile.TasteProfile! with
            {
                Affinities =
                [
                    .. Enumerable.Range(1, 7).Select(i => new TasteAffinityDto { Kind = TasteAffinityKind.Genre, DisplayName = $"Genre {i}", Score = 1d / i, ItemCount = 9 - i }),
                    .. Enumerable.Range(1, 5).Select(i => new TasteAffinityDto { Kind = TasteAffinityKind.Actor, DisplayName = $"Actor {i}", Score = 1d / i, ItemCount = 9 - i }),
                    .. Enumerable.Range(1, 3).Select(i => new TasteAffinityDto { Kind = TasteAffinityKind.Decade, DisplayName = $"20{i}0", Score = 1d / i, ItemCount = 9 - i })
                ]
            }
        };

        var cut = ctx.Render<SocialUserProfileView>(p => p.Add(x => x.LoadProfileAsync, _ => Task.FromResult<SocialUserProfileDto?>(profile)));

        cut.FindAll(".taste-domain__genre").Should().HaveCount(5);
        cut.FindAll(".taste-domain__others").Should().ContainSingle();
        var facts = cut.FindAll(".taste-domain__fact");
        facts.Select(f => f.QuerySelector("dt")!.TextContent).Should().Equal("TasteDecades", "TasteActors");
        facts[1].TextContent.Should().Contain("Actor 3").And.NotContain("Actor 4");
        cut.FindAll(".taste-domain__link").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldShowTheSharingHintAndTheStatsShortcut_OnlyOnTheOwnProfile()
    {
        using var ctx = CreateContext();
        using var ownCtx = CreateContext(viewerId: _ownerId);

        var other = ctx.Render<SocialUserProfileView>(p => p.Add(x => x.LoadProfileAsync, _ => Task.FromResult<SocialUserProfileDto?>(Profile())));
        var own = ownCtx.Render<SocialUserProfileView>(p => p.Add(x => x.LoadProfileAsync, _ => Task.FromResult<SocialUserProfileDto?>(Profile())));

        other.FindAll("a.social-user-profile__stats-link").Should().BeEmpty();
        other.FindAll(".k7-alert--info").Should().BeEmpty();
        own.Find("a.social-user-profile__stats-link").GetAttribute("href").Should().Be("/my-space/stats");
        own.FindAll(".k7-alert--info").Should().ContainSingle();
    }

    [Test]
    public void Render_ShouldShowOneTabPerSection_AndSwitchToTheOneClicked()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<SocialUserProfileView>(p => p.Add(x => x.LoadProfileAsync, _ => Task.FromResult<SocialUserProfileDto?>(Profile())));

        var tabs = cut.FindAll(".k7-tab");
        tabs.Should().HaveCount(2);
        cut.FindAll(".taste-domain").Should().NotBeEmpty();

        tabs[1].Click();

        cut.FindAll(".taste-domain").Should().BeEmpty();
        cut.FindAll(".k7-tab--active").Should().ContainSingle();
    }

    [Test]
    public void Render_ShouldOpenTheTabOfTheAddress_AndKeepTheOneClickedInIt()
    {
        using var ctx = CreateContext();
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo($"/users/{_ownerId}?tab=activity");
        var loads = 0;

        var cut = ctx.Render<SocialUserProfileView>(p => p.Add(x => x.LoadProfileAsync, _ =>
        {
            loads++;
            return Task.FromResult<SocialUserProfileDto?>(Profile());
        }));

        cut.FindAll(".taste-domain").Should().BeEmpty();

        cut.FindAll(".k7-tab")[0].Click();
        cut.FindAll(".taste-domain").Should().NotBeEmpty();
        navigation.Uri.Should().EndWith($"/users/{_ownerId}");

        cut.FindAll(".k7-tab")[1].Click();
        cut.FindAll(".taste-domain").Should().BeEmpty();
        navigation.Uri.Should().EndWith("?tab=activity");
        loads.Should().Be(1);
    }

    [Test]
    public void Render_ShouldOpenTheFirstTab_WhenTheProfileDoesNotHaveTheOneOfTheAddress()
    {
        using var ctx = CreateContext();
        ctx.Services.GetRequiredService<NavigationManager>().NavigateTo("/users/x?tab=lists");

        var cut = ctx.Render<SocialUserProfileView>(p => p.Add(x => x.LoadProfileAsync, _ => Task.FromResult<SocialUserProfileDto?>(Profile())));

        cut.FindAll(".taste-domain").Should().NotBeEmpty();
    }

    [Test]
    public void Render_ShouldShowNoTabBar_WhenTheProfileHasASingleSection()
    {
        using var ctx = CreateContext();
        var profile = Profile() with { VisibleSections = new SocialUserProfileVisibleSectionsDto { TasteProfile = true } };

        var cut = ctx.Render<SocialUserProfileView>(p => p.Add(x => x.LoadProfileAsync, _ => Task.FromResult<SocialUserProfileDto?>(profile)));

        cut.FindAll(".k7-tab").Should().BeEmpty();
        cut.FindAll(".taste-domain").Should().NotBeEmpty();
    }

    private static SocialUserProfileDto Profile() => new()
    {
        Identity = new SocialUserIdentityDto { IsFederated = false, LocalUserId = _ownerId, DisplayName = "Alice" },
        VisibleSections = new SocialUserProfileVisibleSectionsDto { TasteProfile = true, PlaybackHistory = true },
        TasteProfile = new TasteProfileDto
        {
            SampleSize = 12,
            VideoSampleSize = 9,
            MusicSampleSize = 3,
            MusicPlayCount = 40,
            Affinities =
            [
                new TasteAffinityDto { Kind = TasteAffinityKind.Genre, EntityId = Guid.NewGuid(), DisplayName = "Heist", Score = 1, ItemCount = 5 },
                new TasteAffinityDto { Kind = TasteAffinityKind.Genre, EntityId = Guid.NewGuid(), DisplayName = "Western", Score = 0.35, ItemCount = 2 },
                new TasteAffinityDto { Kind = TasteAffinityKind.Studio, EntityId = Guid.NewGuid(), DisplayName = "A24", Score = 1, ItemCount = 3 },
                new TasteAffinityDto { Kind = TasteAffinityKind.Director, EntityId = _personId, DisplayName = "Jane Doe", Score = 1, ItemCount = 2 },
                new TasteAffinityDto { Kind = TasteAffinityKind.Actor, EntityId = _actorId, DisplayName = "John Roe", Score = 1, ItemCount = 3 },
                new TasteAffinityDto { Kind = TasteAffinityKind.Genre, Domain = TasteDomain.Music, EntityId = Guid.NewGuid(), DisplayName = "Jazz", Score = 1, ItemCount = 3 },
                new TasteAffinityDto { Kind = TasteAffinityKind.Artist, Domain = TasteDomain.Music, EntityId = _artistId, DisplayName = "The Band", Score = 1, ItemCount = 2 }
            ]
        }
    };

    private static BunitContext CreateContext(Guid? viewerId = null)
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var libraries = Substitute.For<ILibraryService>();
        libraries.GetLibraryGroupsAsync(Arg.Any<CancellationToken>())
            .Returns([new LibraryGroupDto { Id = _movieGroupId, Title = "Movies", MediaType = LibraryMediaType.Movie }]);

        var reviews = Substitute.For<IReviewService>();
        reviews.GetReviewPreferencesAsync(Arg.Any<CancellationToken>()).Returns(new ReviewPreferencesDto());

        ctx.Services.AddLocalization();
        ctx.Services.AddSingleton(libraries);
        ctx.Services.AddSingleton(reviews);
        ctx.Services.AddSingleton(Substitute.For<IMediaService>());
        var users = Substitute.For<IUserAdminService>();
        if (viewerId is { } id)
            users.GetCurrentUserAsync(Arg.Any<CancellationToken>()).Returns(new K7.Shared.Dtos.Users.UserDto
            {
                Id = id,
                UserName = "viewer",
                Role = "User",
                Created = DateTimeOffset.UtcNow,
                IsActive = true,
                IsGuest = false,
                HasPin = false,
                CapabilityOverrides = [],
                LibraryExclusions = [],
                MediaExclusions = []
            });

        ctx.Services.AddSingleton(users);
        ctx.Services.AddSingleton(Substitute.For<ISocialUserService>());
        ctx.Services.AddSingleton(Substitute.For<IPageFilterStorage>());
        ctx.Services.AddSingleton(Substitute.For<IK7DialogService>());
        ctx.Services.AddSingleton(Substitute.For<IK7Snackbar>());
        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        return ctx;
    }
}
