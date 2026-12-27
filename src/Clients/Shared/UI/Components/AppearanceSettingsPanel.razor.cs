using System.Web;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Constants;
using K7.Shared.Dtos;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using K7.Shared.Theming;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// Personal appearance settings: theme, accent, text size and corners, for every device or for
/// one type of device picked in the device selector, and the user's own themes. Changes show at
/// once and save on their own. While a device type is picked the app previews its look.
/// </summary>
public partial class AppearanceSettingsPanel : IDisposable
{
    private readonly SettingsFormTracker<AppearancePreferencesDto> _tracker = new();
    private SettingsAutoSaveSession<AppearancePreferencesDto>? _session;
    private AppearancePreferencesDto _preferences = new();
    private DeviceType _deviceType = DeviceType.Unknown;

    // Server defaults: the theme shared by every device as the server has it. It is stored
    // apart from the sets (it is the default theme older apps read), so it is saved apart.
    private string _savedServerThemeId = BuiltInThemes.DefaultDarkId;

    // Unknown stands for "all devices": the shared settings.
    private DeviceType _scope = DeviceType.Unknown;

    private const string PageParameter = "page";

    private MediaPageKind _pageKind;
    private bool _loaded;

    [Inject] private ThemeService ThemeService { get; set; } = default!;
    [Inject] private IUserPreferencesService PreferencesService { get; set; } = default!;
    [Inject] private IDeviceService DeviceService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private IServerInfoService ServerInfoService { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private IStringLocalizer<InterfaceSettingsSplit> PagesL { get; set; } = default!;

    /// <summary>
    /// Edits the defaults of the server (theme, corners, media pages and players, for the
    /// accounts that did not set them up) instead of the preferences of the user. Like them,
    /// one set shared by every device and a set of its own for a type of device. Accent and
    /// text size are not offered: a server theme carries the accent, and the text size is for
    /// each user to choose. Unlike the preferences of a user, nothing is saved on change: the
    /// defaults reach every account, so the host page saves them (<see cref="SaveChangesAsync"/>)
    /// or drops them (<see cref="CancelChanges"/>) from its save bar.
    /// </summary>
    [Parameter] public bool ServerDefaults { get; set; }

    /// <summary>The part of the settings on screen. Reset and the defaults state follow it.</summary>
    [Parameter] public AppearancePanelSection Section { get; set; }

    /// <summary>Raised when the save state or the defaults state changed, so the host can refresh its action bar.</summary>
    [Parameter] public EventCallback OnStateChanged { get; set; }

    public SettingsSaveState SaveState => _session?.State ?? SettingsSaveState.Idle;

    public bool IsBusy => _session?.IsBusy ?? false;

    /// <summary>Changes not saved yet. Only the defaults of the server wait for a save.</summary>
    public bool IsDirty => _session?.IsDirty ?? false;

    public bool IsOnDefaults => Section switch
    {
        AppearancePanelSection.MediaPages => AllSettings.All(s => s.IsMediaPagesDefault),
        AppearancePanelSection.AudioPlayer => AllSettings.All(s => s.IsAudioPlayerDefault),
        AppearancePanelSection.VideoPlayer => AllSettings.All(s => s.IsVideoPlayerDefault),
        // The look of the server out of the box: the dark base and the standard corners everywhere.
        _ when ServerDefaults => FindServerTheme(_preferences.Default.ThemeId).Id == BuiltInThemes.DefaultDarkId
            && AllSettings.All(s => s.CornerStyle == AppearanceCornerStyle.Default)
            && _preferences.DeviceOverrides.Values.All(s => s.ThemeId is null),
        _ => _preferences.Default.IsLookDefault && _preferences.DeviceOverrides.Values.All(SameLookAsShared)
    };

    /// <summary>What the account chose, on any type of device. The defaults of the server have no marks.</summary>
    private SettingOverrides? Overrides => ServerDefaults
        ? null
        : new SettingOverrides(
            AppearanceChoices.List(
                _preferences,
                ThemeService.ServerDefaultThemeId,
                ThemeService.ServerSkins,
                [.. ThemeService.ServerThemes.Select(theme => new CustomThemeDto { Id = theme.Id, Name = theme.CustomName ?? theme.Id })]),
            FollowServerAsync);

    /// <summary>The media pages and the players each belong to the account or to the server as a whole.</summary>
    private string? PageChoiceId => Section switch
    {
        AppearancePanelSection.MediaPages => SettingIds.Interface(InterfaceSettingNames.MediaPages),
        AppearancePanelSection.AudioPlayer => SettingIds.Interface(InterfaceSettingNames.MusicPlayer),
        AppearancePanelSection.VideoPlayer => SettingIds.Interface(InterfaceSettingNames.VideoPlayer),
        _ => null
    };

    private string PageChoiceLabel => PagesL[Section switch
    {
        AppearancePanelSection.MediaPages => "MediaPages",
        AppearancePanelSection.AudioPlayer => "AudioPlayer",
        _ => "VideoPlayer"
    }];

    private IEnumerable<AppearanceSettingsDto> AllSettings =>
        _preferences.DeviceOverrides.Values.Append(_preferences.Default);

    /// <summary>The set of the picked scope as stored: its own, or the shared one it follows.</summary>
    private AppearanceSettingsDto Stored => _preferences.Resolve(_scope);

    /// <summary>
    /// What the picked scope shows: its stored set, with the media pages and players of the
    /// server where the user set nothing up.
    /// </summary>
    private AppearanceSettingsDto Current => ServerDefaults ? Stored : Stored.WithServerSkins(ThemeService.ServerDefaultSkins);

    /// <summary>True when the look on screen is not the one this device keeps after leaving the page.</summary>
    private bool IsPreviewOnly => !ServerDefaults && !ReferenceEquals(Stored, _preferences.Resolve(_deviceType));

    // The defaults of the server are a presentation for accounts, not "your devices".
    private string ScopeHintPrefix => ServerDefaults ? "ServerScopeHint" : "ScopeHint";

    private string ScopeHint => _scope is DeviceType.Unknown
        ? L[$"{ScopeHintPrefix}_All"]
        : string.Format(L[IsLookCustomized(_scope) ? $"{ScopeHintPrefix}_Own" : $"{ScopeHintPrefix}_Shared"], L[$"Device_{_scope}"]);

    // A type of device of the server without a theme of its own shows the shared one.
    private string ActiveThemeId => ServerDefaults
        ? FindServerTheme(Current.ThemeId ?? _preferences.Default.ThemeId).Id
        : ThemeService.ResolveTheme(Current.ThemeId).Id;

    private string AccentValue => Current.AccentColor ?? ThemeService.ResolveTheme(Current.ThemeId).Palette.Accent;

    private bool ThemeLimitReached => _preferences.CustomThemes.Count >= AppearancePreferencesDto.MaxCustomThemes;

    private IReadOnlyList<ThemeDefinition> AllThemes =>
        [.. BuiltInThemes.All, .. ThemeService.ServerThemes, .. _preferences.CustomThemes.Select(ThemeService.ToDefinition)];

    private IReadOnlyList<ThemeDefinition> ServerSelectableThemes => [.. BuiltInThemes.All, .. ThemeService.ServerThemes];

    /// <summary>What a default theme can be: a built-in theme or a theme of this server.</summary>
    private ThemeDefinition FindServerTheme(string? themeId) =>
        BuiltInThemes.Find(themeId)
        ?? ThemeService.ServerThemes.FirstOrDefault(t => t.Id == themeId)
        ?? BuiltInThemes.DefaultDark;

    private IReadOnlyList<ButtonGroupOption<AppearanceTextSize>> TextSizeOptions =>
    [
        new(AppearanceTextSize.Small, L["TextSize_Small"]),
        new(AppearanceTextSize.Default, L["TextSize_Default"]),
        new(AppearanceTextSize.Large, L["TextSize_Large"]),
        new(AppearanceTextSize.ExtraLarge, L["TextSize_ExtraLarge"])
    ];

    private IReadOnlyList<ButtonGroupOption<AppearanceCornerStyle>> CornerOptions =>
    [
        new(AppearanceCornerStyle.Square, L["Corners_Square"]),
        new(AppearanceCornerStyle.Default, L["Corners_Default"]),
        new(AppearanceCornerStyle.Round, L["Corners_Round"])
    ];

    protected override async Task OnInitializedAsync()
    {
        _pageKind = PageOf(Navigation.Uri);
        Navigation.LocationChanged += OnLocationChanged;
        _deviceType = await DeviceService.GetDeviceTypeAsync();

        if (ServerDefaults)
        {
            ServerSkinsDto? skins = null;
            _savedServerThemeId = ThemeService.ServerDefaultThemeId;
            try
            {
                var serverInfo = await ServerInfoService.GetServerInfoAsync();
                skins = serverInfo?.ToServerSkins();
                if (serverInfo is not null)
                    _savedServerThemeId = FindServerTheme(serverInfo.DefaultTheme).Id;
            }
            catch (HttpRequestException)
            {
                // Offline: start from what the app knows, the save will report the failure.
                skins = ThemeService.ServerSkins;
            }

            _preferences = new AppearancePreferencesDto
            {
                Default = skins?.Default.Copy() ?? new AppearanceSettingsDto(),
                DeviceOverrides = skins?.DeviceOverrides.ToDictionary(p => p.Key, p => p.Value.Copy()) ?? []
            };
            _preferences.Default.ThemeId = _savedServerThemeId;
            _scope = DeviceType.Unknown;
            ThemeService.ThemeOnChange += OnServerLookChanged;
        }
        else
        {
            var onScreen = ThemeService.HasUserPreferences;
            try
            {
                _preferences = onScreen
                    ? ThemeService.CopyPreferences()
                    : await PreferencesService.GetAppearancePreferencesAsync();
            }
            catch (HttpRequestException)
            {
                // Offline: edit what the app already shows, the save will report the failure.
                _preferences = ThemeService.Preferences;
            }

            // Open on what this device shows: its own set when it has one, the shared one otherwise.
            _scope = _preferences.HasDeviceOverride(_deviceType) ? _deviceType : DeviceType.Unknown;
            if (onScreen)
                ThemeService.ShowFor(_scope);
            else
                Show(_scope);
        }

        _tracker.Capture(_preferences);
        _session = new SettingsAutoSaveSession<AppearancePreferencesDto>(
            _tracker,
            () => _loaded ? _preferences : null,
            SaveAsync,
            InvokeAsync,
            NotifyStateChanged,
            ex => Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error));
        _loaded = true;
        ThemeService.RemoteApplied += OnRemoteApplied;
        await OnStateChanged.InvokeAsync();
    }

    protected override void OnAfterRender(bool firstRender)
    {
        // The defaults of the server wait for the save bar of the host page.
        if (!ServerDefaults)
            _session?.OnAfterRender();
    }

    /// <summary>Saves the defaults of the server being edited.</summary>
    public Task SaveChangesAsync() => _session?.SaveAsync() ?? Task.CompletedTask;

    /// <summary>Drops the changes not saved yet and shows the saved defaults again.</summary>
    public void CancelChanges()
    {
        if (!_loaded || !ServerDefaults || !IsDirty)
            return;

        _preferences = _tracker.Restore();
        Show(_scope);
        NotifyStateChanged();
    }

    public void Dispose()
    {
        Navigation.LocationChanged -= OnLocationChanged;
        ThemeService.RemoteApplied -= OnRemoteApplied;
        ThemeService.ThemeOnChange -= OnServerLookChanged;

        // Defaults of the server left without saving: they are dropped, and the app goes back
        // to the saved ones instead of keeping what was only being tried.
        if (_loaded && ServerDefaults && IsDirty)
        {
            _preferences = _tracker.Restore();
            Show(_scope);
        }

        _session?.Dispose();

        // Leave the preview of another device type.
        if (_loaded && !ServerDefaults)
            ThemeService.ShowFor(_deviceType);
    }

    /// <summary>
    /// Back to the server look on every device. Custom themes are kept: they are the user's
    /// own work, not a setting.
    /// </summary>
    public async Task ResetAsync()
    {
        if (_session is null)
            return;

        if (ServerDefaults)
        {
            // Like any change to the defaults of the server, the reset waits for the save bar.
            foreach (var settings in AllSettings)
            {
                switch (Section)
                {
                    case AppearancePanelSection.MediaPages:
                        settings.ResetMediaPages();
                        break;
                    case AppearancePanelSection.AudioPlayer:
                        settings.ResetAudioPlayer();
                        break;
                    case AppearancePanelSection.VideoPlayer:
                        settings.ResetVideoPlayer();
                        break;
                    default:
                        // The look of the server: the dark base and the standard corners.
                        settings.ThemeId = null;
                        settings.CornerStyle = AppearanceCornerStyle.Default;
                        break;
                }
            }

            if (Section == AppearancePanelSection.Look)
                _preferences.Default.ThemeId = BuiltInThemes.DefaultDarkId;

            Show(_scope);
            NotifyStateChanged();
            return;
        }

        if (Section != AppearancePanelSection.Look)
        {
            // Only what this page shows goes back to the defaults, on every device type.
            await _session.RunAsync(async () =>
            {
                foreach (var settings in AllSettings)
                {
                    if (Section == AppearancePanelSection.MediaPages)
                        settings.ResetMediaPages();
                    else if (Section == AppearancePanelSection.AudioPlayer)
                        settings.ResetAudioPlayer();
                    else
                        settings.ResetVideoPlayer();
                }

                await SaveAsync();
                _tracker.Capture(_preferences);
                Show(_scope);
            });
            return;
        }

        await _session.RunAsync(async () =>
        {
            var reset = LookReset();
            if (reset.CustomThemes.Count == 0 && reset.Cards is null && reset.Default.IsDefault && reset.DeviceOverrides.Count == 0)
                await PreferencesService.ResetAppearancePreferencesAsync();
            else
                await PreferencesService.UpdateAppearancePreferencesAsync(reset);

            _preferences = reset;
            _tracker.Capture(reset);
            ThemeService.Apply(reset, _scope);
        });
    }

    /// <summary>
    /// The preferences once the look is reset: custom themes, cards and the skins of pages and
    /// players (the place of the mini player with them) are kept, they have their own pages.
    /// </summary>
    private AppearancePreferencesDto LookReset()
    {
        var reset = new AppearancePreferencesDto { CustomThemes = _preferences.CustomThemes, Cards = _preferences.Cards };
        CopySkins(_preferences.Default, reset.Default);
        foreach (var (deviceType, settings) in _preferences.DeviceOverrides)
        {
            if (settings.IsMediaPagesDefault && settings.IsPlayersDefault)
                continue;

            var kept = new AppearanceSettingsDto();
            CopySkins(settings, kept);
            reset.DeviceOverrides[deviceType] = kept;
        }

        return reset;
    }

    private static void CopySkins(AppearanceSettingsDto from, AppearanceSettingsDto to)
    {
        to.CopyMediaPagesFrom(from);
        to.CopyAudioPlayerFrom(from);
        to.CopyVideoPlayerFrom(from);
        to.MediaPagesOwn = from.MediaPagesOwn;
        to.AudioPlayerOwn = from.AudioPlayerOwn;
        to.VideoPlayerOwn = from.VideoPlayerOwn;
    }

    // A device type whose look is the default one only exists for its skins.
    private static bool SameLookAsShared(AppearanceSettingsDto settings) => settings.IsLookDefault;

    private Task SaveAsync() => ServerDefaults
        ? SaveServerDefaultsAsync()
        : PreferencesService.UpdateAppearancePreferencesAsync(_preferences);

    private async Task SaveServerDefaultsAsync()
    {
        var themeId = FindServerTheme(_preferences.Default.ThemeId).Id;
        if (themeId != _savedServerThemeId)
        {
            await ServerInfoService.UpdateDefaultThemeAsync(themeId);
            _savedServerThemeId = themeId;
        }

        await ServerInfoService.UpdateDefaultSkinsAsync(EditedServerSkins());
    }

    private ServerSkinsDto EditedServerSkins() =>
        new() { Default = _preferences.Default, DeviceOverrides = _preferences.DeviceOverrides };

    /// <summary>
    /// Shows the preferences being edited. The defaults of the server are not a look of this
    /// account: they go to the app as what it falls back on.
    /// </summary>
    private void Show(DeviceType deviceType)
    {
        if (ServerDefaults)
        {
            ThemeService.SetServerSkins(AppearanceSkins.ParseSet(AppearanceSkins.Serialize(EditedServerSkins())));
            ThemeService.SetServerDefaultThemeId(_preferences.Default.ThemeId);
        }
        else
            ThemeService.Apply(_preferences, deviceType);
    }

    /// <summary>
    /// First change of the user to the part on screen (media pages or one player): it stops
    /// following the server, starting from what the server showed so nothing else moves.
    /// </summary>
    private void MakeOwn(AppearanceSettingsDto settings, DeviceType device)
    {
        if (ServerDefaults)
            return;

        var server = ThemeService.ServerSkins?.Resolve(device);
        switch (Section)
        {
            case AppearancePanelSection.MediaPages when !settings.OwnsMediaPages:
                if (server is not null)
                    settings.CopyMediaPagesFrom(server);
                settings.MediaPagesOwn = true;
                break;
            case AppearancePanelSection.AudioPlayer when !settings.OwnsAudioPlayer:
                if (server is not null)
                    settings.CopyAudioPlayerFrom(server);
                settings.AudioPlayerOwn = true;
                break;
            case AppearancePanelSection.VideoPlayer when !settings.OwnsVideoPlayer:
                if (server is not null)
                    settings.CopyVideoPlayerFrom(server);
                settings.VideoPlayerOwn = true;
                break;
        }
    }

    // Another device changed the preferences while this page is open: it goes on from them
    // instead of saving its older copy over them at the next change.
    private void OnRemoteApplied() => InvokeAsync(() =>
    {
        if (ServerDefaults)
            return;

        _preferences = ThemeService.Preferences;
        _tracker.Capture(_preferences);
        if (_scope is not DeviceType.Unknown && ThemeService.DeviceType != _scope)
            Show(_scope);

        NotifyStateChanged();
    }).FireAndForget();

    // The themes of the server changed on the page that hosts this panel: draw the picker again.
    private void OnServerLookChanged() => InvokeAsync(StateHasChanged).FireAndForget();

    private void NotifyStateChanged()
    {
        StateHasChanged();
        OnStateChanged.InvokeAsync().FireAndForget();
    }

    private Task FollowServerAsync(SettingOverrideDto choice)
    {
        AppearanceChoices.Release(_preferences, choice.Name);
        Show(_scope);
        NotifyStateChanged();
        return Task.CompletedTask;
    }

    private void Commit()
    {
        Show(_scope);
        OnStateChanged.InvokeAsync().FireAndForget();
    }

    /// <summary>
    /// The settings a change goes to. A device type that still follows the shared settings gets
    /// its own copy on its first change.
    /// </summary>
    private AppearanceSettingsDto Editable()
    {
        if (_scope is DeviceType.Unknown)
            return _preferences.Default;

        if (!_preferences.DeviceOverrides.TryGetValue(_scope, out var settings))
        {
            settings = _preferences.Default.Copy();
            // A type of device of the server follows the shared theme until it gets another one.
            if (ServerDefaults)
                settings.ThemeId = null;
            _preferences.DeviceOverrides[_scope] = settings;
        }

        return settings;
    }

    /// <summary>
    /// A change to one kind of page. The types of device that showed the same page as the shared
    /// settings follow the change: only the ones set apart keep theirs.
    /// </summary>
    private void ChangePage(MediaPageChange change)
    {
        var followers = Followers(change.Kind);
        var settings = Editable();
        MakeOwn(settings, _scope);
        settings.SettleMediaPages();
        change.Apply(settings);
        CopyTo(followers, settings, change.Kind);
        ReleaseUnchanged();
        Commit();
    }

    /// <summary>
    /// One kind of page back to what it follows: the shared settings for a type of device, the
    /// server for the shared ones. A set left with nothing of its own is dropped.
    /// </summary>
    private void ResetPage(MediaPageKind kind)
    {
        var followers = Followers(kind);
        var settings = Editable();
        MakeOwn(settings, _scope);
        settings.CopyPageFrom(FollowedBy(_scope), kind);
        CopyTo(followers, settings, kind);
        ReleaseUnchanged();
        Commit();
    }

    /// <summary>
    /// A change to the player on screen. Like the media pages, the types of device that showed
    /// the shared player follow the change.
    /// </summary>
    private void ChangePlayer(Action<AppearanceSettingsDto> change)
    {
        var followers = PlayerFollowers();
        var settings = Editable();
        MakeOwn(settings, _scope);
        change(settings);
        CopyPlayerTo(followers, settings);
        ReleaseUnchanged();
        Commit();
    }

    /// <summary>The player on screen back to what it follows.</summary>
    private void ResetPlayer()
    {
        var followers = PlayerFollowers();
        var settings = Editable();
        MakeOwn(settings, _scope);
        CopyPlayer(FollowedBy(_scope), settings);
        CopyPlayerTo(followers, settings);
        ReleaseUnchanged();
        Commit();
    }

    private List<DeviceType> PlayerFollowers() => _scope is DeviceType.Unknown
        ? [.. _preferences.DeviceOverrides.Keys.Where(device => !IsPlayerCustomized(device))]
        : [];

    private void CopyPlayerTo(List<DeviceType> devices, AppearanceSettingsDto settings)
    {
        foreach (var device in devices)
        {
            var own = _preferences.DeviceOverrides[device];
            MakeOwn(own, device);
            CopyPlayer(settings, own);
        }
    }

    private void CopyPlayer(AppearanceSettingsDto from, AppearanceSettingsDto to)
    {
        if (Section is AppearancePanelSection.VideoPlayer)
            to.CopyVideoPlayerFrom(from);
        else
            to.CopyAudioPlayerFrom(from);
    }

    private bool IsPlayerCustomized(DeviceType device)
    {
        var shown = ShownOn(device);
        var followed = shown with { };
        CopyPlayer(FollowedBy(device), followed);
        return shown != followed;
    }

    // Back to what everyone has, one change at a time or at once: the pages follow it again.
    private void ReleaseUnchanged()
    {
        foreach (var device in _preferences.DeviceOverrides.Keys.Append(DeviceType.Unknown).ToList())
            ReleaseUnchanged(device);
    }

    private List<DeviceType> Followers(MediaPageKind kind) => _scope is DeviceType.Unknown
        ? [.. _preferences.DeviceOverrides.Keys.Where(device => !IsPageCustomized(device, kind))]
        : [];

    private void CopyTo(List<DeviceType> devices, AppearanceSettingsDto settings, MediaPageKind kind)
    {
        foreach (var device in devices)
        {
            var own = _preferences.DeviceOverrides[device];
            MakeOwn(own, device);
            own.CopyPageFrom(settings, kind);
        }
    }

    private void ReleaseUnchanged(DeviceType device)
    {
        var shared = _preferences.Default;
        var own = _preferences.Resolve(device);
        switch (Section)
        {
            case AppearancePanelSection.MediaPages:
                if (Enum.GetValues<MediaPageKind>().Any(kind => IsPageCustomized(device, kind)))
                    return;
                if (device is DeviceType.Unknown)
                {
                    shared.ResetMediaPages();
                    return;
                }

                own.CopyMediaPagesFrom(shared);
                own.MediaPagesOwn = shared.MediaPagesOwn;
                break;
            case AppearancePanelSection.AudioPlayer:
                if (IsPlayerCustomized(device))
                    return;
                if (device is DeviceType.Unknown)
                {
                    shared.ResetAudioPlayer();
                    return;
                }

                own.CopyAudioPlayerFrom(shared);
                own.AudioPlayerOwn = shared.AudioPlayerOwn;
                break;
            case AppearancePanelSection.VideoPlayer:
                if (IsPlayerCustomized(device))
                    return;
                if (device is DeviceType.Unknown)
                {
                    shared.ResetVideoPlayer();
                    return;
                }

                own.CopyVideoPlayerFrom(shared);
                own.VideoPlayerOwn = shared.VideoPlayerOwn;
                break;
            default:
                return;
        }

        DropIfShared(device);
    }

    // A set that says nothing of its own any more goes away.
    private void DropIfShared(DeviceType device)
    {
        if (!_preferences.DeviceOverrides.TryGetValue(device, out var own))
            return;

        var shared = _preferences.Default;
        var ownTheme = ServerDefaults && own.ThemeId is null ? shared.ThemeId : own.ThemeId;
        var samePages = own.MediaPageOverrides.Count == shared.MediaPageOverrides.Count
            && own.MediaPageOverrides.All(page => shared.MediaPageOverrides.TryGetValue(page.Key, out var skin) && skin == page.Value);
        if (samePages && (own with { MediaPageOverrides = shared.MediaPageOverrides, ThemeId = ownTheme }) == shared)
            _preferences.DeviceOverrides.Remove(device);
    }

    /// <summary>What these devices show, the parts left to the server included.</summary>
    private AppearanceSettingsDto ShownOn(DeviceType device) => ServerDefaults
        ? _preferences.Resolve(device)
        : _preferences.Resolve(device).WithServerSkins(ThemeService.ServerSkins?.Resolve(device));

    /// <summary>What these devices show without media pages of their own.</summary>
    private AppearanceSettingsDto FollowedBy(DeviceType device)
    {
        if (device is not DeviceType.Unknown)
            return ServerDefaults ? _preferences.Default : _preferences.Default.WithServerSkins(ThemeService.ServerSkins?.Resolve(device));

        return ServerDefaults ? new AppearanceSettingsDto() : ThemeService.ServerSkins?.Default ?? new AppearanceSettingsDto();
    }

    private bool IsPageCustomized(DeviceType device, MediaPageKind kind) =>
        !(kind is MediaPageKind.Season && device is DeviceType.TV)
        && !ShownOn(device).SamePage(FollowedBy(device), kind);

    private bool IsPageCustomized(MediaPageKind kind) =>
        _preferences.DeviceOverrides.Keys.Append(DeviceType.Unknown).Any(device => IsPageCustomized(device, kind));

    // The page named in the address. Without one, a search result can lead to a setting only some
    // pages have: open on one of them.
    private static MediaPageKind PageOf(string address)
    {
        var name = HttpUtility.ParseQueryString(new Uri(address).Query)[PageParameter];
        return Enum.TryParse<MediaPageKind>(name, ignoreCase: true, out var kind) && Enum.IsDefined(kind)
                ? kind
                : PageOfSetting(address);
    }

    private static MediaPageKind PageOfSetting(string address) => new (string Setting, MediaPageKind Kind)[]
    {
        ("MediaPageBackground", MediaPageKind.Album),
        ("MediaPageView", MediaPageKind.Collection),
        ("SeasonPage", MediaPageKind.Season)
    }.FirstOrDefault(entry => address.EndsWith($"#{SettingIds.Anchor($"AppearanceSettingsPanel.{entry.Setting}")}", StringComparison.Ordinal)).Kind;

    private void OnScopeChanged(DeviceType scope)
    {
        _scope = scope;
        // A TV has no page for one episode: picking an episode plays it.
        if (_scope is DeviceType.TV && _pageKind is MediaPageKind.Episode)
            OpenPage(MediaPageKind.Series, replace: true);

        Show(_scope);
    }

    private void OpenPage(MediaPageKind kind) => OpenPage(kind, replace: false);

    // The page being set up is in the address: back returns to the one before, and a reload or a
    // link opens the same one.
    private void OpenPage(MediaPageKind kind, bool replace)
    {
        _pageKind = kind;
        var address = Navigation.Uri.Split('#')[0];
        Navigation.NavigateTo(
            Navigation.GetUriWithQueryParameters(address, new Dictionary<string, object?>
            {
                [PageParameter] = kind is MediaPageKind.Movie ? null : kind.ToString().ToLowerInvariant()
            }),
            replace: replace);
    }

    private void OnLocationChanged(object? sender, LocationChangedEventArgs e) => InvokeAsync(() =>
    {
        // Leaving the section: the page stays as it is until it is gone.
        if (Section != AppearancePanelSection.MediaPages || !IsSamePath(e.Location))
            return;

        var kind = PageOf(e.Location);
        if (_scope is DeviceType.TV && kind is MediaPageKind.Episode)
            kind = MediaPageKind.Series;
        if (kind == _pageKind)
            return;

        _pageKind = kind;
        StateHasChanged();
    }).FireAndForget();

    private static bool IsSamePath(string address) =>
        new Uri(address).AbsolutePath.EndsWith("/interface/media-pages", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A change to the look. The types of device that showed the shared look, and only have
    /// pages or players of their own, go on following it.
    /// </summary>
    private void ChangeLook(Action<AppearanceSettingsDto> change)
    {
        List<DeviceType> followers = _scope is DeviceType.Unknown
            ? [.. _preferences.DeviceOverrides.Keys.Where(device => !IsLookCustomized(device))]
            : [];
        change(Editable());
        foreach (var device in followers)
            CopySharedLook(_preferences.DeviceOverrides[device]);

        DropIfShared(_scope);
        Commit();
    }

    /// <summary>These devices have a theme, an accent, a text size or corners of their own.</summary>
    private bool IsLookCustomized(DeviceType device)
    {
        if (!_preferences.DeviceOverrides.TryGetValue(device, out var own))
            return false;

        var shared = own with { };
        CopySharedLook(shared);
        return own.ThemeId != shared.ThemeId
            || own.AccentColor != shared.AccentColor
            || own.TextSize != shared.TextSize
            || own.CornerStyle != shared.CornerStyle
            || own.CornerStyleOwn != shared.CornerStyleOwn;
    }

    private void CopySharedLook(AppearanceSettingsDto to)
    {
        var shared = _preferences.Default;
        // A type of device of the server follows the shared theme by having none.
        to.ThemeId = ServerDefaults ? null : shared.ThemeId;
        to.AccentColor = shared.AccentColor;
        to.TextSize = shared.TextSize;
        to.CornerStyle = shared.CornerStyle;
        to.CornerStyleOwn = shared.CornerStyleOwn;
    }

    /// <summary>Only the look goes back: the pages and players of these devices have their own reset.</summary>
    private void ResetScopeLook()
    {
        if (!_preferences.DeviceOverrides.TryGetValue(_scope, out var own))
            return;

        CopySharedLook(own);
        DropIfShared(_scope);
        Commit();
    }

    private void OnThemeChanged(string themeId) => ChangeLook(settings =>
    {
        // The shared theme again on a type of device of the server: it follows it from now on.
        settings.ThemeId = ServerDefaults && _scope is not DeviceType.Unknown && themeId == _preferences.Default.ThemeId
            ? null
            : themeId;
    });

    private void OnAccentChanged(string color)
    {
        if (!ThemeColorMath.IsHex(color))
            return;

        ChangeLook(settings => settings.AccentColor = ThemeColorMath.Normalize(color));
    }

    private void ClearAccent() => ChangeLook(settings => settings.AccentColor = null);

    private void OnTextSizeChanged(AppearanceTextSize size) => ChangeLook(settings => settings.TextSize = size);

    private void OnCornerStyleChanged(AppearanceCornerStyle style) => ChangeLook(settings =>
    {
        settings.CornerStyle = style;
        // The standard corners are a choice of the user from now on, not the ones of the server.
        settings.CornerStyleOwn = !ServerDefaults;
    });

    private void AddTheme(CustomThemeDto theme)
    {
        if (ThemeLimitReached)
            return;

        _preferences.CustomThemes.Add(theme);
        ChangeLook(settings => settings.ThemeId = theme.Id);
    }

    private void ReplaceTheme(CustomThemeDto theme)
    {
        var index = _preferences.CustomThemes.FindIndex(t => t.Id == theme.Id);
        if (index < 0)
            return;

        _preferences.CustomThemes[index] = theme;
        Commit();
    }

    private void RemoveTheme(CustomThemeDto theme)
    {
        _preferences.CustomThemes.RemoveAll(t => t.Id == theme.Id);
        foreach (var settings in _preferences.DeviceOverrides.Values.Append(_preferences.Default))
        {
            if (settings.ThemeId == theme.Id)
                settings.ThemeId = null;
        }

        Commit();
    }
}
