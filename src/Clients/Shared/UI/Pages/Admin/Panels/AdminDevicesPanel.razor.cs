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
using Microsoft.AspNetCore.Components.Web.Virtualization;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

public partial class AdminDevicesPanel : IAsyncDisposable
{
    [Inject] private IDeviceApiService K7ServerService { get; set; } = default!;
    [Inject] private IUserAdminService UserService { get; set; } = default!;
    [Inject] private IDeviceStorageService DeviceStorageService { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private NavigationManager NavigationManager { get; set; } = default!;
    [Inject] private IPageFilterStorage PageFilterStorage { get; set; } = default!;
    [Inject] private ISpatialNavService SpatialNav { get; set; } = default!;

    private const string BasePath = "/admin/devices";
    private const string FilterStorageKey = "admin.devices";
    private const string OutdatedValue = "outdated";
    private const string VisitorsShownValue = "shown";
    private const int SearchDelayMs = 300;

    private static readonly string[] _filterKeys =
        ["userId", "type", "client", "system", "source", "version", "visitors", "sort", "q"];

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

    private static readonly IEqualityComparer<DeviceDto> _sameDevice =
        EqualityComparer<DeviceDto>.Create((a, b) => a?.Id == b?.Id, d => d.Id.GetHashCode());

    private bool _isLoading = true;
    private bool _loadFailed;
    private DeviceListLoader? _loader;
    private K7EntityVirtualList<DeviceDto>? _list;
    private Guid? _openDeviceId;
    private int _returnToIndex = -1;
    private int _totalCount;
    private Guid? _firstDeviceId;
    private DeviceDto? _detail;
    private DeviceCodecSummaryDto? _codecs;
    private AdminDevicesFilterState _filters = new();
    private bool _filtersOpen;
    private bool _pendingQuerySync;
    private string _searchText = "";
    private CancellationTokenSource? _searchDelay;
    private string? _currentDeviceId;
    private bool _selectionMode;
    private bool _selecting;
    private bool _deleting;
    private readonly HashSet<Guid> _selectedIds = [];
    private Dictionary<Guid, string> _userNames = [];
    private Task? _userNamesTask;
    private SelectionModeKeyboardBinder? _selectionKeys;

    /// <summary>Device whose sheet is open. Null shows the list (plus a default sheet on wide screens).</summary>
    [Parameter] public Guid? DeviceId { get; set; }

    /// <summary>The device of the address does not exist anymore.</summary>
    private bool DetailMissing { get; set; }

    private bool IsDeviceOpen => DeviceId is not null && !DetailMissing;

    private bool HasActiveFilter => _filters with { Sort = DevicesOrderingOption.LastSeenDesc } != new AdminDevicesFilterState();

    private IEnumerable<KeyValuePair<Guid, string>> UserOptions =>
        _userNames.OrderBy(u => u.Value, StringComparer.CurrentCultureIgnoreCase);

    private int SelectedCount => _selectedIds.Count;
    private bool AllSelected => _totalCount > 0 && _selectedIds.Count >= _totalCount;

    protected override async Task OnInitializedAsync()
    {
        _selectionKeys = new SelectionModeKeyboardBinder(
            SpatialNav,
            onEscape: () => _ = InvokeAsync(OnSelectionEscape),
            onSelectAll: () => _ = InvokeAsync(OnSelectionSelectAllAsync));

        _currentDeviceId = DeviceStorageService.Get(PreferenceKeys.DEVICE_ID);

        // A link with filters wins over the remembered ones, and does not replace them.
        if (PageFilterUrlSync.HasAnyQuery(NavigationManager, _filterKeys))
        {
            _filters = ReadFiltersFromQuery();
        }
        else if (await LoadRememberedFiltersAsync() is { } remembered)
        {
            _filters = remembered;
            _pendingQuerySync = true;
        }

        _searchText = _filters.Search ?? "";

        await Task.WhenAll(LoadListAsync(), GetUserNamesAsync());
        _isLoading = false;
        await LoadDetailAsync();
    }

    protected override async Task OnParametersSetAsync()
    {
        // Where the sheet is its own screen, the list was hidden and lost its place.
        if (DeviceId is null && _openDeviceId is { } closed)
            _returnToIndex = _loader?.IndexOf(closed) ?? -1;
        _openDeviceId = DeviceId;

        // The first load reads the sheet itself, once the list is known.
        if (!_isLoading)
            await LoadDetailAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_isLoading)
            return;

        if (_pendingQuerySync)
        {
            _pendingQuerySync = false;
            PageFilterUrlSync.SetQuery(NavigationManager, BuildFilterQuery());
        }

        if (_returnToIndex >= 0 && _list is not null)
        {
            var index = _returnToIndex;
            _returnToIndex = -1;
            await _list.ScrollToItemAsync(index);
        }
    }

    public async ValueTask DisposeAsync()
    {
        _searchDelay?.Cancel();
        _searchDelay?.Dispose();
        if (_selectionKeys is not null)
            await _selectionKeys.DisposeAsync();
    }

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

    /// <summary>Starts the list of the current filters over: its first page and its count.</summary>
    private async Task LoadListAsync()
    {
        var loader = new DeviceListLoader(K7ServerService, BuildQuery(), GetUserNamesAsync);
        _loader = loader;
        try
        {
            var first = await loader.GetRangeAsync(0, 1);
            if (_loader != loader)
                return;

            _loadFailed = false;
            _totalCount = loader.TotalCount;
            _firstDeviceId = first.Count > 0 ? first[0].Id : null;
        }
        catch
        {
            if (_loader != loader)
                return;

            _loadFailed = true;
            _totalCount = 0;
            _firstDeviceId = null;
        }
    }

    private async Task ReloadAsync()
    {
        await LoadListAsync();
        await LoadDetailAsync();
    }

    private async ValueTask<ItemsProviderResult<DeviceDto>> ProvideDevicesAsync(ItemsProviderRequest request)
    {
        if (_loader is not { } loader)
            return new ItemsProviderResult<DeviceDto>([], 0);

        try
        {
            var devices = await loader.GetRangeAsync(request.StartIndex, request.Count);
            return new ItemsProviderResult<DeviceDto>(devices, loader.TotalCount);
        }
        catch
        {
            if (_loader == loader)
            {
                _loadFailed = true;
                await InvokeAsync(StateHasChanged);
            }

            return new ItemsProviderResult<DeviceDto>([], loader.TotalCount);
        }
    }

    /// <summary>Reads the device of the address, else the first of the list, with its capabilities.</summary>
    private async Task LoadDetailAsync()
    {
        if ((DeviceId ?? _firstDeviceId) is not { } id)
        {
            _detail = null;
            _codecs = null;
            return;
        }

        if (_detail?.Id == id)
        {
            DetailMissing = false;
            return;
        }

        _detail = null;
        _codecs = null;
        DetailMissing = false;
        DeviceDto? device;
        try
        {
            device = await K7ServerService.GetDeviceAsync(id);
        }
        catch
        {
            device = null;
        }

        // Another device was opened meanwhile.
        if ((DeviceId ?? _firstDeviceId) != id)
            return;

        _detail = device;
        DetailMissing = device is null;
        _codecs = device is null ? null : DeviceCodecDisplay.FromCapabilities(device.PlaybackCapabilities);
    }

    private GetDevicesQuery BuildQuery() => new()
    {
        UserIds = _filters.UserId is { } userId ? [userId] : null,
        DeviceTypes = _filters.DeviceType is { } type ? [type] : null,
        ClientTypes = _filters.ClientType is { } client ? [client] : null,
        OperatingSystems = _filters.OperatingSystem is { } system ? [system] : null,
        InstallSources = _filters.InstallSource is { } source ? [source] : null,
        OutdatedOnly = _filters.OutdatedOnly ? true : null,
        ExcludeShareVisitors = _filters.ShowShareVisitors ? null : true,
        Search = _filters.Search,
        OrderBy = [_filters.Sort]
    };

    private Dictionary<string, string?> BuildFilterQuery() => new()
    {
        ["userId"] = _filters.UserId?.ToString(),
        ["type"] = _filters.DeviceType?.ToString(),
        ["client"] = _filters.ClientType?.ToString(),
        ["system"] = _filters.OperatingSystem?.ToString(),
        ["source"] = _filters.InstallSource?.ToString(),
        ["version"] = _filters.OutdatedOnly ? OutdatedValue : null,
        ["visitors"] = _filters.ShowShareVisitors ? VisitorsShownValue : null,
        ["sort"] = _filters.Sort == DevicesOrderingOption.LastSeenDesc ? null : _filters.Sort.ToString(),
        ["q"] = _filters.Search
    };

    private AdminDevicesFilterState ReadFiltersFromQuery()
    {
        var query = PageFilterUrlSync.GetQuery(NavigationManager);
        return new AdminDevicesFilterState(
            Guid.TryParse(Value("userId"), out var userId) ? userId : null,
            Parse<DeviceType>(Value("type")),
            Parse<ClientType>(Value("client")),
            Parse<K7.Server.Domain.Enums.OperatingSystem>(Value("system")),
            Parse<DeviceInstallSource>(Value("source")),
            Value("version") == OutdatedValue,
            Value("visitors") == VisitorsShownValue,
            Parse<DevicesOrderingOption>(Value("sort")) ?? DevicesOrderingOption.LastSeenDesc,
            string.IsNullOrWhiteSpace(Value("q")) ? null : Value("q"));

        string? Value(string key) => query.GetValueOrDefault(key);
    }

    private static T? Parse<T>(string? value) where T : struct, Enum =>
        Enum.TryParse<T>(value, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) ? parsed : null;

    /// <summary>An address of the page that keeps the filters, so that coming back finds them.</summary>
    private string WithFilters(string path)
    {
        var query = string.Join('&', BuildFilterQuery()
            .Where(p => !string.IsNullOrEmpty(p.Value))
            .Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value!)}"));
        return query.Length == 0 ? path : $"{path}?{query}";
    }

    private async Task<AdminDevicesFilterState?> LoadRememberedFiltersAsync()
    {
        try
        {
            return await PageFilterStorage.LoadAsync(
                FilterStorageKey, UiPageFilterJsonContext.Default.AdminDevicesFilterState, CancellationToken.None);
        }
        catch
        {
            return null;
        }
    }

    private async Task ApplyFiltersAsync(AdminDevicesFilterState filters)
    {
        if (filters == _filters)
            return;

        _filters = filters;
        _selectedIds.Clear();
        PageFilterUrlSync.SetQuery(NavigationManager, BuildFilterQuery());
        try
        {
            await PageFilterStorage.SaveAsync(
                FilterStorageKey, filters, UiPageFilterJsonContext.Default.AdminDevicesFilterState, CancellationToken.None);
        }
        catch
        {
            // A full or private-mode storage must not break the page.
        }

        await ReloadAsync();
    }

    private Task ResetFiltersAsync()
    {
        _searchDelay?.Cancel();
        _searchText = "";
        return ApplyFiltersAsync(new AdminDevicesFilterState(Sort: _filters.Sort));
    }

    private async Task OnSearchChanged(string? value)
    {
        _searchText = value ?? "";
        _searchDelay?.Cancel();
        _searchDelay?.Dispose();
        var delay = _searchDelay = new CancellationTokenSource();
        try
        {
            await Task.Delay(SearchDelayMs, delay.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        var search = _searchText.Trim();
        await ApplyFiltersAsync(_filters with { Search = search.Length == 0 ? null : search });
    }

    private bool IsCurrentDevice(DeviceDto device)
    {
        return !string.IsNullOrEmpty(_currentDeviceId)
            && device.Id.ToString().Equals(_currentDeviceId, StringComparison.OrdinalIgnoreCase);
    }

    private void EnterSelectionMode()
    {
        _selectionMode = true;
        _selectedIds.Clear();
        _ = _selectionKeys?.SetEnabledAsync(true);
    }

    private void ExitSelectionMode()
    {
        if (!_selectionMode)
            return;

        _selectionMode = false;
        _selectedIds.Clear();
        _ = _selectionKeys?.SetEnabledAsync(false);
    }

    private void ToggleSelection(Guid id)
    {
        if (!_selectedIds.Remove(id))
            _selectedIds.Add(id);
    }

    private async Task ToggleSelectAllAsync()
    {
        if (AllSelected)
            _selectedIds.Clear();
        else
            await SelectAllAsync();
    }

    /// <summary>Selects every result of the filters, also the ones the list has not read yet.</summary>
    private async Task SelectAllAsync()
    {
        if (_loader is not { } loader || _selecting)
            return;

        _selecting = true;
        try
        {
            var devices = await loader.GetAllAsync();
            if (_loader != loader || !_selectionMode)
                return;

            _selectedIds.Clear();
            _selectedIds.UnionWith(devices.Select(d => d.Id));
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
        finally
        {
            _selecting = false;
        }
    }

    private void OnSelectionEscape()
    {
        if (_deleting)
            return;

        ExitSelectionMode();
        StateHasChanged();
    }

    private async Task OnSelectionSelectAllAsync()
    {
        if (!_selectionMode || _deleting)
            return;

        await SelectAllAsync();
        StateHasChanged();
    }

    private bool IsSelected(Guid id) => _selectedIds.Contains(id);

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

        await ReloadAfterDeleteAsync([device.Id]);
    }

    private async Task ReloadAfterDeleteAsync(IReadOnlyCollection<Guid> deletedIds)
    {
        if (_detail is { } detail && deletedIds.Contains(detail.Id))
            _detail = null;

        await LoadListAsync();

        // The sheet of a deleted device leads back to the list, which then opens its first one.
        if (DeviceId is { } open && deletedIds.Contains(open))
            NavigationManager.NavigateTo(WithFilters(BasePath), replace: true);
        else
            await LoadDetailAsync();
    }

    private async Task ConfirmDeleteSelectedAsync()
    {
        if (_selectedIds.Count == 0 || _deleting)
            return;

        var count = _selectedIds.Count;
        var result = await DialogService.ShowMessageBoxAsync(
            L["DeleteSelectedTitle"],
            string.Format(L["DeleteSelectedMessage"], count),
            yesText: S["Delete"],
            cancelText: S["Cancel"]);

        if (result != true)
            return;

        _deleting = true;
        var ids = _selectedIds.ToList();
        int failed;
        try
        {
            failed = await K7ServerService.DeleteDevicesAsync(ids);
        }
        catch
        {
            failed = count;
        }
        finally
        {
            _deleting = false;
        }

        ExitSelectionMode();
        await ReloadAfterDeleteAsync(failed == count ? [] : ids);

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
