using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Users;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class SettingsSearchDialogTests
{
    private BunitContext _ctx = null!;
    private IK7DialogInstance _dialog = null!;
    private IFeatureAccessService _access = null!;

    [SetUp]
    public void SetUp()
    {
        _ctx = new BunitContext();
        _ctx.Services.AddLogging();
        _ctx.Services.AddLocalization(options => options.ResourcesPath = "Resources");
        _ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        _dialog = Substitute.For<IK7DialogInstance>();
        _access = Substitute.For<IFeatureAccessService>();
        var users = Substitute.For<IUserAdminService>();
        users.GetCurrentUserAsync(Arg.Any<CancellationToken>()).Returns(new UserDto
        {
            Id = Guid.NewGuid(),
            UserName = "ada",
            Role = "User",
            Created = DateTimeOffset.UnixEpoch,
            IsActive = true,
            IsGuest = false,
            HasPin = false,
            CapabilityOverrides = [],
            LibraryExclusions = [],
            MediaExclusions = []
        });
        _ctx.Services.AddSingleton(_access);
        _ctx.Services.AddSingleton(users);
        _ctx.Services.AddSingleton(Substitute.For<IDeviceService>());
        _ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    [Test]
    public void Enter_ShouldOpenTheFirstResult()
    {
        var cut = Render();

        cut.Find("input").Input("trakt");
        cut.Find("input").KeyDown("Enter");

        _dialog.Received(1).Close(Arg.Is<K7DialogResult>(result => (string?)result.Data == "/settings/scrobbling"));
    }

    [Test]
    public void Results_ShouldSayWhomTheyApplyTo_OnlyForAnAdministrator()
    {
        var cut = Render();
        cut.Find("input").Input("trakt");
        cut.FindAll(".settings-search__result").Should().ContainSingle();
        cut.FindAll(".k7-chip").Should().BeEmpty();

        _access.HasCapabilityAsync(Capability.CanAccessAdmin).ReturnsForAnyArgs(true);
        cut = Render();
        cut.Find("input").Input("trakt");
        cut.FindAll(".settings-search__result .k7-chip").Should().HaveCountGreaterThan(1);
    }

    [Test]
    public void Arrows_ShouldChooseTheResultThatEnterOpens()
    {
        _access.HasCapabilityAsync(Capability.CanAccessAdmin).ReturnsForAnyArgs(true);
        var cut = Render();
        cut.Find("input").Input("trakt");

        cut.Find("input").KeyDown("ArrowDown");

        cut.FindAll("[role=option]")[1].GetAttribute("aria-selected").Should().Be("true");
        cut.Find("input").GetAttribute("aria-activedescendant").Should().Be("settings-search-result-1");

        cut.Find("input").KeyDown("ArrowUp");
        cut.Find("input").KeyDown("ArrowUp");

        cut.FindAll("[role=option]")[^1].GetAttribute("aria-selected").Should().Be("true");
    }

    [Test]
    public void Focus_ShouldNotAskForTheFocusAgain()
    {
        var cut = Render();
        var before = EditModeCalls();

        cut.Find("input").Focus();

        EditModeCalls().Should().Be(before);
    }

    [Test]
    public void Search_ShouldSayThatNothingWasFound()
    {
        var cut = Render();

        cut.Find("input").Input("zzzz");

        cut.FindAll("[data-testid='settings-search-empty']").Should().ContainSingle();
    }

    private int EditModeCalls() =>
        _ctx.JSInterop.Invocations.Count(invocation => invocation.Identifier == "SpatialNav.startEditing");

    private IRenderedComponent<CascadingValue<IK7DialogInstance>> Render() =>
        _ctx.Render<CascadingValue<IK7DialogInstance>>(parameters => parameters
            .Add(p => p.Value, _dialog)
            .AddChildContent<SettingsSearchDialog>());
}
