using System.Text.Json.Serialization.Metadata;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Serialization;
using K7.Server.Domain.Common;
using K7.Server.Domain.Enums;
using K7.Shared;
using K7.Shared.Dtos.Devices;
using K7.Shared.Dtos.Requests;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

public partial class AdminDevicesPanel
{
    [Inject] private IDeviceApiService K7ServerService { get; set; } = default!;
    [Inject] private IUserAdminService UserService { get; set; } = default!;
    [Inject] private IDeviceStorageService DeviceStorageService { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    private const string BasePath = "/admin/devices";
    private const string OutdatedValue = "outdated";
    private const string VisitorsShownValue = "shown";

    private static readonly DeviceType[] _deviceTypes =
        [DeviceType.Desktop, DeviceType.Phone, DeviceType.Tablet, DeviceType.TV, DeviceType.Watch];

    private static readonly ClientType[] _clientTypes = [ClientType.Native, ClientType.Web, ClientType.External];

    private static readonly K7.Server.Domain.Enums.OperatingSystem[] _systems =
        [.. Enum.GetValues<K7.Server.Domain.Enums.OperatingSystem>().Where(s => s != K7.Server.Domain.Enums.OperatingSystem.Unknown)];

    private static readonly DeviceInstallSource[] _sources =
    [
        DeviceInstallSource.GooglePlay,
        DeviceInstallSource.AmazonAppstore,
        DeviceInstallSource.Sideload,
        DeviceInstallSource.Flatpak,
        DeviceInstallSource.Other
    ];

    private DeviceCodecSummaryDto? _codecs;
    private string? _currentDeviceId;
    private Dictionary<Guid, string> _userNames = [];
    private Task? _userNamesTask;

    /// <summary>Device whose sheet is open. Null shows the list (plus a default sheet on wide screens).</summary>
    [Parameter] public Guid? DeviceId { get; set; }

    protected override string ListPath => BasePath;
    protected override string FilterStorageKey => "admin.devices";
    protected override JsonTypeInfo<AdminDevicesFilterState> FilterTypeInfo => UiPageFilterJsonContext.Default.AdminDevicesFilterState;
    protected override AdminDevicesFilterState DefaultFilters { get; } = new();
    protected override string? OpenKey => DeviceId?.ToString("N");
    protected override bool ListItemsArePartial => true;

    private IEnumerable<KeyValuePair<Guid, string>> UserOptions =>
        _userNames.OrderBy(u => u.Value, StringComparer.CurrentCultureIgnoreCase);

    protected override string KeyOf(DeviceDto item) => item.Id.ToString("N");

    protected override PagedListLoader<DeviceDto> CreateLoader(AdminDevicesFilterState filters) =>
        new DeviceListLoader(K7ServerService, BuildQuery(filters), GetUserNamesAsync);

    protected override Task<DeviceDto?> ReadItemAsync(string key) => K7ServerService.GetDeviceAsync(Guid.Parse(key));

    protected override string? GetSearch(AdminDevicesFilterState filters) => filters.Search;

    protected override AdminDevicesFilterState WithSearch(AdminDevicesFilterState filters, string? search) =>
        filters with { Search = search };

    protected override AdminDevicesFilterState ClearFilters(AdminDevicesFilterState filters) => new(Sort: filters.Sort);

    protected override async Task LoadContextAsync()
    {
        _currentDeviceId = DeviceStorageService.Get(PreferenceKeys.DEVICE_ID);
        await GetUserNamesAsync();
    }

    protected override Task OnDetailChangedAsync(DeviceDto? item)
    {
        _codecs = item is null ? null : DeviceCodecDisplay.FromCapabilities(item.PlaybackCapabilities);
        return Task.CompletedTask;
    }

    protected override void OnSelectionFailed(Exception exception) =>
        Snackbar.Add(string.Format(S["ErrorWithDetails"], exception.Message), K7Severity.Error);

    private async Task<IReadOnlyDictionary<Guid, string>> GetUserNamesAsync()
    {
        await (_userNamesTask ??= LoadUserNamesAsync());
        return _userNames;
    }

    /// <summary>Devices only carry user ids: names come from the user list.</summary>
    private async Task LoadUserNamesAsync()
    {
        try
        {
            var users = await UserService.GetUsersAsync();
            _userNames = users.ToDictionary(u => u.Id, u => SystemUserLabel.ForUser(u, S) ?? u.UserName ?? u.Email ?? "");
        }
        catch
        {
            // Best effort: the list falls back to a user count.
        }
    }

    private static GetDevicesQuery BuildQuery(AdminDevicesFilterState filters) => new()
    {
        UserIds = filters.UserId is { } userId ? [userId] : null,
        DeviceTypes = filters.DeviceType is { } type ? [type] : null,
        ClientTypes = filters.ClientType is { } client ? [client] : null,
        OperatingSystems = filters.OperatingSystem is { } system ? [system] : null,
        InstallSources = filters.InstallSource is { } source ? [source] : null,
        OutdatedOnly = filters.OutdatedOnly ? true : null,
        ExcludeShareVisitors = filters.ShowShareVisitors ? null : true,
        Search = filters.Search,
        OrderBy = [filters.Sort]
    };

    protected override IReadOnlyDictionary<string, string?> ToQuery(AdminDevicesFilterState filters) => new Dictionary<string, string?>
    {
        ["userId"] = filters.UserId?.ToString(),
        ["type"] = filters.DeviceType?.ToString(),
        ["client"] = filters.ClientType?.ToString(),
        ["system"] = filters.OperatingSystem?.ToString(),
        ["source"] = filters.InstallSource?.ToString(),
        ["version"] = filters.OutdatedOnly ? OutdatedValue : null,
        ["visitors"] = filters.ShowShareVisitors ? VisitorsShownValue : null,
        ["sort"] = filters.Sort == DevicesOrderingOption.LastSeenDesc ? null : filters.Sort.ToString(),
        ["q"] = filters.Search
    };

    protected override AdminDevicesFilterState FromQuery(IReadOnlyDictionary<string, string> query)
    {
        return new AdminDevicesFilterState(
            ParseGuid(Value("userId")),
            ParseEnum<DeviceType>(Value("type")),
            ParseEnum<ClientType>(Value("client")),
            ParseEnum<K7.Server.Domain.Enums.OperatingSystem>(Value("system")),
            ParseEnum<DeviceInstallSource>(Value("source")),
            Value("version") == OutdatedValue,
            Value("visitors") == VisitorsShownValue,
            ParseEnum<DevicesOrderingOption>(Value("sort")) ?? DevicesOrderingOption.LastSeenDesc,
            NullIfBlank(Value("q")));

        string? Value(string key) => query.GetValueOrDefault(key);
    }

    private bool IsCurrentDevice(DeviceDto device)
    {
        return !string.IsNullOrEmpty(_currentDeviceId)
            && device.Id.ToString().Equals(_currentDeviceId, StringComparison.OrdinalIgnoreCase);
    }

    private async Task DeleteDeviceAsync(DeviceDto device)
    {
        var result = await DialogService.ShowMessageBoxAsync(
            L["DeleteDeviceTitle"],
            L["DeleteDeviceConfirmation"],
            yesText: L["Delete"],
            cancelText: L["Cancel"]);

        if (result is not true)
            return;

        try
        {
            await K7ServerService.DeleteDeviceAsync(device.Id);
        }
        catch
        {
            Snackbar.Add(L["DeleteFailed"], K7Severity.Error);
            return;
        }

        await ReloadAfterDeleteAsync([KeyOf(device)]);
    }

    private async Task ConfirmDeleteSelectedAsync()
    {
        if (SelectedCount == 0 || SelectionBusy)
            return;

        var count = SelectedCount;
        var result = await DialogService.ShowMessageBoxAsync(
            L["DeleteSelectedTitle"],
            string.Format(L["DeleteSelectedMessage"], count),
            yesText: S["Delete"],
            cancelText: S["Cancel"]);

        if (result != true)
            return;

        SelectionBusy = true;
        var keys = SelectedKeys.ToList();
        int failed;
        try
        {
            failed = await K7ServerService.DeleteDevicesAsync([.. keys.Select(Guid.Parse)]);
        }
        catch
        {
            failed = count;
        }
        finally
        {
            SelectionBusy = false;
        }

        ExitSelectionMode();
        await ReloadAfterDeleteAsync(failed == count ? [] : keys);

        if (failed == 0)
            Snackbar.Add(string.Format(L["DeleteSelectedSuccess"], count), K7Severity.Success);
        else if (failed == count)
            Snackbar.Add(L["DeleteSelectedError"], K7Severity.Error);
        else
            Snackbar.Add(string.Format(L["DeleteSelectedPartial"], count - failed, failed), K7Severity.Warning);
    }

    private static string GetDeviceIcon(DeviceType deviceType) => deviceType switch
    {
        DeviceType.Desktop => Phosphor.Desktop,
        DeviceType.Phone => Phosphor.DeviceMobile,
        DeviceType.Tablet => Phosphor.DeviceTablet,
        DeviceType.TV => Phosphor.Television,
        DeviceType.Watch => Phosphor.Watch,
        _ => Phosphor.Devices,
    };

    private string GetDeviceName(DeviceDto device) =>
        string.IsNullOrWhiteSpace(device.DeviceName) ? L["UnknownDevice"] : device.DeviceName;

    /// <summary>Names of the device's users, or their count when names could not be loaded.</summary>
    private string GetUserNames(DeviceDto device)
    {
        if (device.Users.Count == 0)
            return "";

        var names = device.Users
            .Select(u => _userNames.GetValueOrDefault(u.Id, ""))
            .Where(name => name.Length > 0)
            .ToList();

        return names.Count > 0
            ? string.Join(", ", names)
            : string.Format(L["UserCount"], device.Users.Count);
    }

    /// <summary>Secondary line of the list: who uses the device and when it was last seen.</summary>
    private string GetRowSummary(DeviceDto device)
    {
        var users = GetUserNames(device);
        var lastSeen = device.LastSeen.LocalDateTime.ToString("g");
        return users.Length > 0 ? $"{users} - {lastSeen}" : lastSeen;
    }

    private static string? GetSystemLabel(DeviceDto device)
    {
        var name = device.OperatingSystem == K7.Server.Domain.Enums.OperatingSystem.Unknown
            ? ""
            : GetSystemName(device.OperatingSystem);
        var system = $"{name} {device.OperatingSystemVersion}".Trim();
        return system.Length == 0 ? null : system;
    }

    private static string GetSystemName(K7.Server.Domain.Enums.OperatingSystem system) =>
        system == K7.Server.Domain.Enums.OperatingSystem.MacCatalyst ? "macOS" : system.ToString();

    private string GetSourceLabel(DeviceInstallSource source) => source switch
    {
        DeviceInstallSource.GooglePlay => "Google Play",
        DeviceInstallSource.AmazonAppstore => "Amazon Appstore",
        DeviceInstallSource.Flatpak => "Flatpak",
        DeviceInstallSource.Sideload => L["SourceSideload"],
        DeviceInstallSource.Other => L["SourceOther"],
        _ => L["SourceUnknown"]
    };

    /// <summary>The package of a store K7 has no name for.</summary>
    private static string? GetSourceHint(DeviceDto device) =>
        AppInstallSources.Classify(device.InstallSource) == DeviceInstallSource.Other ? device.InstallSource : null;

    private static string? GetScreenLabel(DeviceDto device)
    {
        if (device.DisplayResolutionWidth > 0 && device.DisplayResolutionHeight > 0)
            return $"{device.DisplayResolutionWidth:0}x{device.DisplayResolutionHeight:0}";

        if (device.DisplayScreenWidth > 0 && device.DisplayScreenHeight > 0)
            return $"{device.DisplayScreenWidth:0}x{device.DisplayScreenHeight:0}";

        return null;
    }

    private string GetDeviceTypeLabel(DeviceType deviceType) => deviceType switch
    {
        DeviceType.Desktop => L["DeviceTypeDesktop"],
        DeviceType.Phone => L["DeviceTypePhone"],
        DeviceType.Tablet => L["DeviceTypeTablet"],
        DeviceType.TV => L["DeviceTypeTv"],
        DeviceType.Watch => L["DeviceTypeWatch"],
        _ => L["UnknownDevice"]
    };

    private string GetClientTypeLabel(ClientType clientType) => clientType switch
    {
        ClientType.Native => L["ClientTypeNative"],
        ClientType.Web => L["ClientTypeWeb"],
        ClientType.External => L["ClientTypeExternal"],
        _ => L["UnknownDevice"]
    };

    private string GetBrowserLabel(Browser browser) => browser switch
    {
        Browser.Chrome => "Chrome",
        Browser.Firefox => "Firefox",
        Browser.Edge => "Edge",
        Browser.Safari => "Safari",
        Browser.Opera => "Opera",
        _ => L["ClientTypeWeb"]
    };
}
