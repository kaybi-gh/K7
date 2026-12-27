using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.Services.Diagnostics;
using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Diagnostics;
using K7.Shared.Dtos.Requests;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Pages;

[TestFixture]
public class AdminReportsPanelTests
{
    private IDiagnosticsService _api = null!;
    private IPageFilterStorage _storage = null!;

    private BunitContext CreateContext(
        List<ClientDiagnosticReportListItemDto> reports, bool recentServer = true, AdminReportsFilterState? remembered = null)
    {
        var ctx = new BunitContext();
        _api = Substitute.For<IDiagnosticsService>();
        _api.GetDiagnosticReportsPageAsync(default!, default, default).ReturnsForAnyArgs(
            new PaginatedListDto<ClientDiagnosticReportListItemDto> { Items = reports, TotalCount = reports.Count, FilteredByServer = recentServer });
        _api.GetDiagnosticReportFiltersAsync().ReturnsForAnyArgs(recentServer ? new ClientDiagnosticReportFiltersDto() : null);
        _storage = Substitute.For<IPageFilterStorage>();
        _storage.LoadAsync<AdminReportsFilterState>(default!, default!, default).ReturnsForAnyArgs(remembered);

        ctx.Services.AddSingleton(_api);
        ctx.Services.AddSingleton(_storage);
        ctx.Services.AddSingleton(Substitute.For<IDiagnosticReportSaver>());
        ctx.Services.AddSingleton(Substitute.For<IDeviceStorageService>());
        ctx.Services.AddSingleton(Substitute.For<IDeviceService>());
        ctx.Services.AddSingleton(Substitute.For<IFeatureAccessService>());
        ctx.Services.AddSingleton(Substitute.For<IK7DialogService>());
        ctx.Services.AddSingleton(Substitute.For<IK7Snackbar>());
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        AddLocalizer<AdminReportsPanel>(ctx);
        AddLocalizer<SettingsMirrorLink>(ctx);
        AddLocalizer<SharedResource>(ctx);
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        return ctx;
    }

    private static void AddLocalizer<T>(BunitContext ctx)
    {
        var localizer = Substitute.For<IStringLocalizer<T>>();
        localizer[Arg.Any<string>()].Returns(call => new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(localizer);
    }

    [Test]
    public void Load_ShouldFollowTheLinkAndKeepTheRememberedFilters_WhenUrlHasFilters()
    {
        var deviceId = Guid.NewGuid();
        using var ctx = CreateContext([new()], remembered: new AdminReportsFilterState(Platform: "Web"));
        ctx.Services.GetRequiredService<NavigationManager>().NavigateTo($"/admin/reports?deviceId={deviceId}");

        ctx.Render<AdminReportsPanel>();

        _api.Received().GetDiagnosticReportsPageAsync(
            Arg.Is<ClientDiagnosticReportsPageRequest>(r => r.DeviceId == deviceId && r.Platform == null),
            1, Arg.Any<int>(), Arg.Any<CancellationToken>());
        _storage.DidNotReceiveWithAnyArgs().SaveAsync<AdminReportsFilterState>(default!, default!, default!, default);
    }

    [Test]
    public void Load_ShouldPutTheRememberedFiltersInTheUrl_WhenUrlHasNone()
    {
        using var ctx = CreateContext([new()], remembered: new AdminReportsFilterState(Platform: "Web"));

        ctx.Render<AdminReportsPanel>();

        ctx.Services.GetRequiredService<NavigationManager>().Uri.Should().Contain("platform=Web");
    }

    [Test]
    public void Load_ShouldSayNothingMatches_WhenTheFiltersKeepNothing()
    {
        using var ctx = CreateContext([], remembered: new AdminReportsFilterState(Search: "nobody"));

        var cut = ctx.Render<AdminReportsPanel>();

        cut.Markup.Should().Contain("NoMatch").And.Contain("ResetFilters").And.NotContain("EmptyHint");
    }

    [Test]
    public void Load_ShouldFilterItselfAndHideTheChoices_WhenTheServerDoesNotPage()
    {
        using var ctx = CreateContext(
            [new() { Id = Guid.NewGuid(), UserName = "ada" }, new() { Id = Guid.NewGuid(), UserName = "grace" }],
            recentServer: false,
            remembered: new AdminReportsFilterState(Search: "GRA"));

        var cut = ctx.Render<AdminReportsPanel>();

        cut.FindComponent<K7ResultCount>().Instance.Count.Should().Be(1);
        cut.HasComponent<K7Select<string>>().Should().BeFalse();
    }
}
