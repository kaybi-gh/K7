using System.Globalization;
using System.Text.Json.Serialization.Metadata;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Layout;
using K7.Clients.Shared.UI.Pages;
using K7.Clients.Shared.UI.Serialization;
using K7.Shared;
using K7.Shared.Dtos;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Components.Dialogs;

/// <summary>
/// The settings this device keeps for itself: they never leave it, and other devices of the
/// account have their own. Sign-in data, caches and copies of account settings are not listed.
/// </summary>
public partial class DeviceSettingsDialog
{
    private const double BytesPerGigabyte = 1024d * 1024 * 1024;

    /// <summary>The pages whose settings stay on the device.</summary>
    private static readonly Type[] _sources = [typeof(SettingsVideoPlayerPage), typeof(SettingsOfflinePage), typeof(Settings)];

    private readonly List<DeviceSettingGroup> _groups = [];
    private readonly List<string> _filteredLists = [];
    private bool _isLoading = true;

    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = null!;

    [Inject] private IDeviceStorageService Storage { get; set; } = default!;
    [Inject] private IStringLocalizer<SettingsVideoPlayerPage> VideoL { get; set; } = default!;
    [Inject] private IStringLocalizerFactory Localizers { get; set; } = default!;
    [Inject] private IStringLocalizer<SettingsOfflinePage> OfflineL { get; set; } = default!;
    [Inject] private IStringLocalizer<Settings> SettingsL { get; set; } = default!;
    [Inject] private IStringLocalizer<SettingsLayout> LayoutL { get; set; } = default!;
    [Inject] private IStringLocalizer<AdminLayout> AdminL { get; set; } = default!;
    [Inject] private IPageFilterStorage PageFilters { get; set; } = default!;

    protected override async Task OnInitializedAsync()
    {
        await ReadListFiltersAsync();
        AddSettings();
        _isLoading = false;
    }

    /// <summary>The lists whose remembered filters change what they show.</summary>
    private async Task ReadListFiltersAsync()
    {
        var json = UiPageFilterJsonContext.Default;
        await ReadAsync(ListFilterKeys.MyRequests, json.MyRequestsFilterState, new(), L["MyRequests"]);
        await ReadAsync(ListFilterKeys.MyShares, json.MediaSharesFilterState, new(), L["MyShares"]);
        await ReadAsync(ListFilterKeys.Scrobbling, json.ScrobblingFilterState, new(), LayoutL["Scrobbling"]);
        await ReadAsync(ListFilterKeys.AdminRequests, json.AdminRequestsFilterState, new(), AdminL["MediaRequests"]);
        await ReadAsync(ListFilterKeys.AdminLibraries, json.AdminLibrariesFilterState, new(), AdminL["Libraries"]);
        await ReadAsync(ListFilterKeys.AdminLibraryGroups, json.AdminLibraryGroupsFilterState, new(), AdminL["LibraryGroups"]);
        await ReadAsync(ListFilterKeys.AdminShares, json.MediaSharesFilterState, new(), AdminL["Shares"]);
        await ReadAsync(ListFilterKeys.AdminRetrospectives, json.AdminRetrospectivesFilterState, new(), AdminL["Retrospectives"]);
        await ReadAsync(ListFilterKeys.AdminUsers, json.AdminUsersFilterState, new(), AdminL["Users"]);
        await ReadAsync(ListFilterKeys.AdminDevices, json.AdminDevicesFilterState, new(), AdminL["Devices"]);
        await ReadAsync(ListFilterKeys.AdminRestrictions, json.AdminRestrictionsFilterState, new(), AdminL["Restrictions"]);
        await ReadAsync(ListFilterKeys.AdminNotifications, json.AdminNotificationsFilterState, new(), AdminL["Notifications"]);
        await ReadAsync(ListFilterKeys.AdminReports, json.AdminReportsFilterState, new(), AdminL["Reports"]);

        async Task ReadAsync<T>(string key, JsonTypeInfo<T> typeInfo, T defaults, string list) where T : class
        {
            if (await PageFilters.LoadAsync(key, typeInfo) is { } filters && !filters.Equals(defaults))
                _filteredLists.Add(list);
        }
    }

    private void AddSettings()
    {
        AddGroup(L["Playback"], Phosphor.Play);
        AddNumber(PreferenceKeys.PLAYER_VOLUME, L["Volume"], volume => volume.ToString("P0", CultureInfo.CurrentCulture));
        AddSwitch(PreferenceKeys.PLAYER_IS_MUTED, L["Muted"]);
        AddNumber(PreferenceKeys.PLAYER_PLAYBACK_RATE, L["PlaybackRate"], rate => $"x{rate.ToString("0.##", CultureInfo.CurrentCulture)}");
        AddSound();
        AddSwitch(PreferenceKeys.VIDEO_AUDIO_PASSTHROUGH, VideoL["AudioPassthrough"]);
        AddText(PreferenceKeys.VIDEO_EXO_BUFFER, VideoL["ExoBuffer"], ("auto", VideoL["BufferAuto"]), ("default", VideoL["BufferDefault"]), ("large", VideoL["BufferLarge"]), ("extralarge", VideoL["BufferExtraLarge"]));
        AddText(PreferenceKeys.VIDEO_HDMI_AFR, VideoL["HdmiAfr"], ("disabled", VideoL["HdmiAfrDisabled"]), ("device", VideoL["HdmiAfrScaleOnDevice"]), ("tv", VideoL["HdmiAfrScaleOnTv"]));
        AddText(PreferenceKeys.VIDEO_DV_DECODE, VideoL["DolbyVision"], ("native", VideoL["DolbyVisionNative"]), ("hevc", VideoL["DolbyVisionHevc"]));
        AddSwitch(PreferenceKeys.VIDEO_MPC_ENABLED, VideoL["MpcExternalPlayer"]);
        AddText(PreferenceKeys.VIDEO_MPC_EXE_PATH, VideoL["MpcExePath"]);
        AddSwitch(PreferenceKeys.SYNCPLAY_ENABLED, L["SyncPlay"]);

        AddGroup(LayoutL["Interface"], Phosphor.Layout);
        AddSwitch(PreferenceKeys.THEME_SONGS_DISABLED_ON_DEVICE, SettingsL["DisableThemeSongsOnDevice"]);
        AddSwitch(PreferenceKeys.SHOW_ADVANCED_SETTINGS, L["ShowAdvanced"]);
        AddSwitch(PreferenceKeys.PAGE_SIDEBAR_COLLAPSED, L["SidebarCollapsed"]);
        AddRemembered(PreferenceKeys.DATA_TABLE_HIDDEN_COLUMNS, L["HiddenColumns"]);
        if (_filteredLists.Count > 0)
            Add(L["ListFilters"], string.Join(", ", _filteredLists));

        AddGroup(LayoutL["Offline"], Phosphor.CloudArrowDown);
        AddNumber(PreferenceKeys.MAX_DOWNLOAD_STORAGE_BYTES, OfflineL["MaxDownloadStorage"], Size);
        AddNumber(PreferenceKeys.MAX_CACHE_STORAGE_BYTES, OfflineL["MaxCacheStorage"], Size);
        AddSwitch(PreferenceKeys.DOWNLOAD_ALLOW_WIFI, OfflineL["AllowWifi"]);
        AddSwitch(PreferenceKeys.DOWNLOAD_ALLOW_MOBILE_DATA, OfflineL["AllowMobileData"]);
        AddNumber(PreferenceKeys.CACHE_LOOKAHEAD_WIFI, OfflineL["LookaheadWifi"], count => count.ToString(CultureInfo.CurrentCulture));
        AddNumber(PreferenceKeys.CACHE_LOOKAHEAD_MOBILE, OfflineL["LookaheadMobile"], count => count.ToString(CultureInfo.CurrentCulture));

        _groups.RemoveAll(group => group.Settings.Count == 0);
    }

    private void AddGroup(string title, string icon) => _groups.Add(new DeviceSettingGroup(title, icon, []));

    /// <summary>Adds to the last group. The label of a setting with a page of its own leads there.</summary>
    private void Add(LocalizedString label, string value) =>
        _groups[^1].Settings.Add(new DeviceSetting(label, value, HrefOf(label)));

    private static string? HrefOf(LocalizedString label) => SettingsCatalog.Settings
        .FirstOrDefault(setting => setting.Label.Key == label.Name && _sources.Contains(setting.Label.Source))?.Href;

    private static string Size(long bytes) =>
        $"{(bytes / BytesPerGigabyte).ToString("0.#", CultureInfo.CurrentCulture)} {(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr" ? "Go" : "GB")}";

    private void AddSound()
    {
        var texts = new InheritedSettingTexts(Localizers);
        foreach (var choice in DeviceSoundSettings.Read(Storage).ToOverrides(new AudioPlayerSettingsDto(), []))
            _groups[^1].Settings.Add(new DeviceSetting(texts.Label(choice), texts.Value(choice), InheritedSettingTexts.Href(choice)));
    }

    private void AddSwitch(PreferenceKey<bool> key, LocalizedString label)
    {
        // Absent when the storage gives back whatever default it is asked for.
        if (Storage.Get(key, true) == Storage.Get(key, false))
            Add(label, S[Storage.Get(key, false) ? "Enabled" : "Disabled"]);
    }

    private void AddNumber<T>(PreferenceKey<T> key, LocalizedString label, Func<T, string> format)
        where T : struct, System.Numerics.INumber<T>
    {
        var value = Storage.Get(key, T.Zero);
        if (value == Storage.Get(key, T.One))
            Add(label, format(value));
    }

    private void AddText(PreferenceKey<string> key, LocalizedString label, params (string Value, string Text)[] texts)
    {
        if (Storage.Get(key) is { Length: > 0 } value)
            Add(label, texts.FirstOrDefault(text => string.Equals(text.Value, value, StringComparison.OrdinalIgnoreCase)).Text ?? value);
    }

    private void AddRemembered(PreferenceKey<string> key, LocalizedString label)
    {
        if (Storage.Get(key) is { Length: > 0 })
            Add(label, L["Remembered"]);
    }

    private sealed record DeviceSettingGroup(string Title, string Icon, List<DeviceSetting> Settings);

    /// <param name="Href">Page of the setting, null when it has none.</param>
    private sealed record DeviceSetting(string Label, string Value, string? Href);
}
