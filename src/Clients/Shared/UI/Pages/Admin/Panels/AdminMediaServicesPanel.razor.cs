using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

public partial class AdminMediaServicesPanel
{
    public const string BasePath = "/admin/media-services";

    /// <summary>Key of the address that opens the sheet of a service that does not exist yet.</summary>
    public const string NewKey = "new";

    private const string WebhookPath = "api/media-requests/import-notifications";

    private DiscoverySettingsDto? _settings;
    private MediaServiceDto? _draft;
    private string? _draftKey;
    private ArrConnectionResultDto? _result;
    private bool _loading = true;
    private bool _saving;
    private bool _testing;

    [Inject] private IDiscoveryService Discovery { get; set; } = default!;
    [Inject] private IK7ServerService ServerService { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    /// <summary>
    /// Service whose sheet is open, or <see cref="NewKey"/>. None shows the list, plus the first
    /// sheet on wide screens.
    /// </summary>
    [Parameter] public string? ItemKey { get; set; }

    private static string NewHref => $"{BasePath}/{NewKey}";

    private bool IsNew => ItemKey == NewKey;

    /// <summary>The service from the address, else the first of the list.</summary>
    private MediaServiceDto? Selected =>
        _settings?.Services.FirstOrDefault(service => service.Id == ItemKey) ?? _settings?.Services.FirstOrDefault();

    private bool IsItemOpen => IsNew || (_settings?.Services.Any(service => service.Id == ItemKey) ?? false);

    private bool IsDirty => _draft is not null && (IsNew || _draft != Selected);

    /// <summary>
    /// The server keeps the key of a saved service and never sends it back. It still uses it
    /// for the sheet as long as the address is the saved one: a key belongs to an address.
    /// </summary>
    private bool KeepsKey =>
        !IsNew
        && _draft is { HasApiKey: true }
        && Selected is { } saved
        && string.Equals(Address(_draft.BaseUrl), Address(saved.BaseUrl), StringComparison.OrdinalIgnoreCase);

    private bool HasTypedKey => !string.IsNullOrWhiteSpace(_draft?.ApiKey);

    private bool HasConnection =>
        _draft is not null
        && Uri.TryCreate(_draft.BaseUrl.Trim(), UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && (HasTypedKey || KeepsKey);

    private string? ApiKeyPlaceholder => KeepsKey ? L["ApiKeyKeptPlaceholder"].Value : null;

    private string ApiKeyHelper
    {
        get
        {
            var kindName = MediaServiceKinds.DisplayName(_draft?.Kind ?? string.Empty);
            if (HasTypedKey || _draft is not { HasApiKey: true } || IsNew)
                return string.Format(L["ApiKeyHint"], kindName);

            return KeepsKey ? L["ApiKeyKept"] : L["ApiKeyAgain"];
        }
    }

    private bool CanSave => IsDirty && HasConnection && !_saving;

    /// <summary>
    /// Address the services call when they import a file. Built on the address this app reaches
    /// the server at: the page address is not the server in the native apps.
    /// </summary>
    private string WebhookUrl
    {
        get
        {
            var baseUri = ServerService.HttpClient?.BaseAddress ?? Navigation.ToAbsoluteUri("/");
            return $"{baseUri.AbsoluteUri.TrimEnd('/')}/{WebhookPath}";
        }
    }

    private string WebhookHeader => $"X-Api-Key: <{L["WebhookApiKeyPlaceholder"]}>";

    protected override Task OnInitializedAsync() => LoadAsync();

    protected override void OnParametersSet() => SyncDraft();

    private static string Address(string? baseUrl) => (baseUrl ?? string.Empty).Trim().TrimEnd('/');

    private static string GetHref(MediaServiceDto service) => $"{BasePath}/{Uri.EscapeDataString(service.Id)}";

    private static string GetKindIcon(string kind)
    {
        var kinds = new[]
        {
            (Supported: MediaServiceKinds.Supports(kind, MediaType.Movie), Icon: Phosphor.FilmSlate),
            (Supported: MediaServiceKinds.Supports(kind, MediaType.Serie), Icon: Phosphor.Television),
            (Supported: MediaServiceKinds.Supports(kind, MediaType.MusicAlbum), Icon: Phosphor.MusicNotes)
        };

        // A kind that fetches one kind of title has its icon; any other is a plain service.
        return kinds.Count(k => k.Supported) == 1 ? kinds.First(k => k.Supported).Icon : Phosphor.HardDrives;
    }

    /// <summary>The kinds of title the discovery settings send to this service.</summary>
    private List<string> GetUses(MediaServiceDto service)
    {
        var uses = new List<string>(3);
        if (_settings?.MovieRoute.ServiceId == service.Id)
            uses.Add(L["TypeMovies"]);
        if (_settings?.SerieRoute.ServiceId == service.Id)
            uses.Add(L["TypeSeries"]);
        if (_settings?.MusicRoute.ServiceId == service.Id)
            uses.Add(L["TypeMusic"]);
        return uses;
    }

    private string SuccessMessage(string kindName) =>
        string.IsNullOrWhiteSpace(_result?.Version)
            ? string.Format(L["TestSuccess"], kindName)
            : string.Format(L["TestSuccessVersion"], kindName, _result.Version);

    private async Task LoadAsync()
    {
        _loading = true;
        try
        {
            _settings = await Discovery.GetDiscoverySettingsAsync();
            _draftKey = null;
            SyncDraft();
        }
        catch (Exception ex)
        {
            // No fallback to default values: saving them would overwrite the real settings.
            _settings = null;
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>The sheet edits a copy: it starts over when another service is opened.</summary>
    private void SyncDraft()
    {
        if (_settings is null)
            return;

        var key = IsNew ? NewKey : Selected?.Id;
        if (key == _draftKey && _draft is not null)
            return;

        ResetDraft();
    }

    private void ResetDraft()
    {
        _draftKey = IsNew ? NewKey : Selected?.Id;
        _draft = IsNew ? new MediaServiceDto { Kind = MediaServiceKinds.All[0] } : Selected;
        _result = null;
    }

    private void UpdateDraft(MediaServiceDto draft)
    {
        // A test says nothing about another address or key.
        if (_draft is not null && (draft.BaseUrl != _draft.BaseUrl || draft.ApiKey != _draft.ApiKey))
            _result = null;

        _draft = draft;
    }

    private void SetKind(string? kind)
    {
        if (_draft is not null && !string.IsNullOrEmpty(kind))
            UpdateDraft(_draft with { Kind = kind });
    }

    private void OpenRoute(MediaServiceDto service)
    {
        var section = MediaServiceKinds.Supports(service.Kind, MediaType.Movie)
            ? AdminRequestSettingsPanel.MoviesSection
            : MediaServiceKinds.Supports(service.Kind, MediaType.MusicAlbum)
                ? AdminRequestSettingsPanel.MusicSection
                : AdminRequestSettingsPanel.SeriesSection;
        Navigation.NavigateTo(AdminRequestSettingsPanel.SectionHref(section));
    }

    private async Task TestConnectionAsync()
    {
        if (_testing || !HasConnection || _draft is null)
            return;

        _testing = true;
        try
        {
            _result = await Discovery.GetArrConnectionOptionsAsync(new ArrConnectionRequest
            {
                BaseUrl = _draft.BaseUrl.Trim(),
                ApiKey = _draft.ApiKey.Trim(),
                Kind = _draft.Kind,
                ServiceId = IsNew ? null : _draft.Id
            });
        }
        catch (Exception ex)
        {
            _result = new ArrConnectionResultDto { Success = false, Error = ex.Message };
        }
        finally
        {
            _testing = false;
        }
    }

    private async Task SaveAsync()
    {
        if (_settings is null || _draft is null || !CanSave)
            return;

        var creating = IsNew;
        var service = _draft with
        {
            Id = creating ? MediaServiceKinds.NewId(_draft.Kind, _settings.Services.Select(s => s.Id)) : _draft.Id,
            Name = string.IsNullOrWhiteSpace(_draft.Name) ? MediaServiceKinds.DisplayName(_draft.Kind) : _draft.Name.Trim(),
            BaseUrl = _draft.BaseUrl.Trim().TrimEnd('/'),
            ApiKey = _draft.ApiKey.Trim(),
            HasApiKey = true
        };

        var saved = await SaveSettingsAsync(
            latest => latest with
            {
                Services = creating || latest.Services.All(s => s.Id != service.Id)
                    ? [.. latest.Services, service]
                    : [.. latest.Services.Select(s => s.Id == service.Id ? service : s)]
            },
            L["SaveSuccess"]);
        if (!saved)
            return;

        // The key stays on the server: the sheet goes back to "a key is kept".
        _draft = _settings.Services.FirstOrDefault(s => s.Id == service.Id) ?? service with { ApiKey = string.Empty };
        _draftKey = service.Id;
        _result = null;
        if (creating)
            Navigation.NavigateTo(GetHref(service), replace: true);
    }

    private async Task DeleteAsync(MediaServiceDto service)
    {
        if (_settings is null || _saving)
            return;

        var uses = GetUses(service);
        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["DeleteTitle"],
            uses.Count == 0
                ? string.Format(L["DeleteMessage"], service.Name)
                : string.Format(L["DeleteMessageUsed"], service.Name, string.Join(", ", uses)),
            yesText: L["Delete"],
            cancelText: S["Cancel"]);
        if (confirmed is not true)
            return;

        // The kinds of title this service took go back to "no service".
        var deleted = await SaveSettingsAsync(
            latest => latest with
            {
                Services = [.. latest.Services.Where(s => s.Id != service.Id)],
                MovieRoute = latest.MovieRoute.ServiceId == service.Id ? new MediaServiceRouteDto() : latest.MovieRoute,
                SerieRoute = latest.SerieRoute.ServiceId == service.Id ? new MediaServiceRouteDto() : latest.SerieRoute,
                MusicRoute = latest.MusicRoute.ServiceId == service.Id ? new MediaServiceRouteDto() : latest.MusicRoute
            },
            L["DeleteSuccess"]);
        if (!deleted)
            return;

        _draftKey = null;
        Navigation.NavigateTo(BasePath, replace: true);
    }

    /// <summary>
    /// Applies a change to the settings as the server has them now, not as this page read them:
    /// the discovery settings are edited on another page, and saving an old copy would undo it.
    /// </summary>
    private async Task<bool> SaveSettingsAsync(Func<DiscoverySettingsDto, DiscoverySettingsDto> change, string message)
    {
        _saving = true;
        try
        {
            await Discovery.UpdateDiscoverySettingsAsync(change(await Discovery.GetDiscoverySettingsAsync()));
            _settings = await Discovery.GetDiscoverySettingsAsync();
            Snackbar.Add(message, K7Severity.Success);
            return true;
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
            return false;
        }
        finally
        {
            _saving = false;
        }
    }

    private async Task CopyWebhookUrlAsync()
    {
        try
        {
            await JS.InvokeVoidAsync("K7.shareOrCopy", WebhookUrl);
            Snackbar.Add(S["CopiedToClipboard"], K7Severity.Success);
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException)
        {
        }
    }
}
