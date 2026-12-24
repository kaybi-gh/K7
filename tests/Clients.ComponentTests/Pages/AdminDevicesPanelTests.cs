using K7.Clients.ComponentTests.Services;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Devices;
using K7.Shared.Dtos.Requests;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Pages;

[TestFixture]
public class AdminDevicesPanelTests
{
    private IDeviceApiService _api = null!;
    private IPageFilterStorage _storage = null!;

    private BunitContext CreateContext(List<DeviceDto> devices, AdminDevicesFilterState? remembered = null)
    {
        var ctx = new BunitContext();
        _api = Substitute.For<IDeviceApiService>();
        _api.GetDevicesAsync(default!).ReturnsForAnyArgs(new PaginatedListDto<DeviceDto>
        {
            Items = devices,
            TotalCount = devices.Count,
            FilteredByServer = true
        });
        _api.GetDeviceAsync(default).ReturnsForAnyArgs(call => devices.FirstOrDefault(d => d.Id == call.Arg<Guid>()));
        _storage = Substitute.For<IPageFilterStorage>();
        _storage.LoadAsync<AdminDevicesFilterState>(default!, default!, default).ReturnsForAnyArgs(remembered);

        ctx.Services.AddSingleton(_api);
        ctx.Services.AddSingleton(_storage);
        ctx.Services.AddSingleton(Substitute.For<IUserAdminService>());
        ctx.Services.AddSingleton(Substitute.For<IDeviceStorageService>());
        ctx.Services.AddSingleton(Substitute.For<IK7DialogService>());
        ctx.Services.AddSingleton(Substitute.For<IK7Snackbar>());
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        AddLocalizer<AdminDevicesPanel>(ctx);
        AddLocalizer<DeviceCodecsPanel>(ctx);
        AddLocalizer<SharedResource>(ctx);
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        return ctx;
    }

    private static void AddLocalizer<T>(BunitContext ctx)
    {
        var localizer = Substitute.For<IStringLocalizer<T>>();
        localizer[Arg.Any<string>()].Returns(call => new LocalizedString(call.Arg<string>(), $"{call.Arg<string>()} {{0}}"));
        ctx.Services.AddSingleton(localizer);
    }

    [Test]
    public void Load_ShouldHideShareVisitorsAndAskForLightRows_WhenNothingIsRemembered()
    {
        using var ctx = CreateContext(DeviceListLoaderTests.Devices(3));

        ctx.Render<AdminDevicesPanel>();

        _api.Received().GetDevicesAsync(
            Arg.Is<GetDevicesQuery>(q => q.ExcludeShareVisitors == true && q.Compact == true && q.UserIds == null),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public void Load_ShouldFollowTheLinkAndKeepTheRememberedFilters_WhenUrlHasFilters()
    {
        var userId = Guid.NewGuid();
        using var ctx = CreateContext(DeviceListLoaderTests.Devices(1), new AdminDevicesFilterState(OutdatedOnly: true));
        ctx.Services.GetRequiredService<NavigationManager>().NavigateTo($"/admin/devices?userId={userId}");

        ctx.Render<AdminDevicesPanel>();

        _api.Received().GetDevicesAsync(
            Arg.Is<GetDevicesQuery>(q => q.UserIds!.Single() == userId && q.OutdatedOnly == null),
            Arg.Any<CancellationToken>());
        _storage.DidNotReceiveWithAnyArgs().SaveAsync<AdminDevicesFilterState>(default!, default!, default!, default);
    }

    [Test]
    public void Load_ShouldPutTheRememberedFiltersInTheUrl_WhenUrlHasNone()
    {
        using var ctx = CreateContext(DeviceListLoaderTests.Devices(1), new AdminDevicesFilterState(OutdatedOnly: true));

        ctx.Render<AdminDevicesPanel>();

        ctx.Services.GetRequiredService<NavigationManager>().Uri.Should().Contain("version=outdated");
    }

    [Test]
    public void Sheet_ShouldShowTheVersionAndTheBadge_WhenAppIsOutdated()
    {
        var device = DeviceListLoaderTests.Devices(1)[0] with
        {
            AppVersion = "1.2.3",
            InstallSource = "com.android.vending",
            IsOutdated = true
        };
        using var ctx = CreateContext([device]);

        var cut = ctx.Render<AdminDevicesPanel>(p => p.Add(c => c.DeviceId, device.Id));

        cut.Markup.Should().Contain("1.2.3").And.Contain("Google Play").And.Contain("Outdated");
    }
}
