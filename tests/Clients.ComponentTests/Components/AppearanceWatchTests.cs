using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Enums;
using K7.Shared.Theming;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class AppearanceWatchTests
{
    private BunitContext _ctx = null!;
    private ThemeService _theme = null!;

    [SetUp]
    public void SetUp()
    {
        _ctx = new BunitContext();
        _ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        _ctx.Services.AddLocalization();
        _ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        _theme = new ThemeService();
        _theme.Apply(new AppearancePreferencesDto(), DeviceType.Desktop);
        _ctx.Services.AddSingleton(_theme);
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    [Test]
    public void Change_ShouldReachThePage_WhenItComesFromAnotherDevice()
    {
        var changes = 0;
        _ctx.Render<AppearanceWatch>(p => p.Add(x => x.OnChange, () => changes++));

        _theme.ApplyRemote(With(MediaPageKind.Movie, MediaHeroStyle.Banner)).Should().BeTrue();

        changes.Should().Be(1);
    }

    [TestCase(MediaPageKind.Album)]
    [TestCase(MediaPageKind.Playlist)]
    [TestCase(MediaPageKind.Collection)]
    public void ListPage_ShouldTakeItsNewHeaderAtOnce(MediaPageKind kind)
    {
        var cut = _ctx.Render<ListPageView>(p => p.Add(x => x.Kind, kind).Add(x => x.Title, "Title"));
        cut.FindAll(".list-page--banner").Should().BeEmpty();

        _theme.ApplyRemote(With(kind, MediaHeroStyle.Banner));

        cut.WaitForAssertion(() => cut.FindAll(".list-page--banner").Should().ContainSingle());
    }

    private static AppearancePreferencesDto With(MediaPageKind kind, MediaHeroStyle hero) =>
        new() { Default = { MediaPageOverrides = { [kind] = new MediaPageSkinDto { Hero = hero } } } };
}
