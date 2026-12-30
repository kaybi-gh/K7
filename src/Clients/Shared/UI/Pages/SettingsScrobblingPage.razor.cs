using System.Text.Json.Serialization.Metadata;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Pages.Dialogs;
using K7.Clients.Shared.UI.Serialization;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Requests;
using K7.Shared.Dtos.Scrobbling;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages;

public partial class SettingsScrobblingPage
{
    private const string BasePath = "/settings/scrobbling";

    private bool _canScrobble;

    /// <summary>Account whose sheet is open. Null shows the list (plus a default sheet on wide screens).</summary>
    [Parameter] public Guid? AccountId { get; set; }

    protected override string ListPath => BasePath;
    protected override string FilterStorageKey => ListFilterKeys.Scrobbling;
    protected override JsonTypeInfo<ScrobblingFilterState> FilterTypeInfo => UiPageFilterJsonContext.Default.ScrobblingFilterState;
    protected override ScrobblingFilterState DefaultFilters { get; } = new();
    protected override string? OpenKey => AccountId?.ToString();

    protected override string KeyOf(UserScrobblerAccountDto item) => item.Id.ToString();

    protected override PagedListLoader<UserScrobblerAccountDto> CreateLoader(ScrobblingFilterState filters)
    {
        var request = new ScrobblerAccountsPageRequest
        {
            IsEnabled = filters.IsEnabled,
            Search = filters.Search
        };
        return new(
            async (number, size) => await Scrobbling.GetAccountsPageAsync(request, number, size),
            KeyOf,
            items => Task.FromResult(SettingsListFilters.Apply(items, request)));
    }

    // An older server ignores the id and sends the whole list.
    protected override async Task<UserScrobblerAccountDto?> ReadItemAsync(string key) =>
        ParseGuid(key) is { } id
            ? (await Scrobbling.GetAccountsPageAsync(new ScrobblerAccountsPageRequest { Id = id }, 1, 1)).Items?.FirstOrDefault(item => item.Id == id)
            : null;

    protected override IReadOnlyDictionary<string, string?> ToQuery(ScrobblingFilterState filters) => new Dictionary<string, string?>
    {
        ["enabled"] = filters.IsEnabled?.ToString(),
        ["q"] = filters.Search
    };

    protected override ScrobblingFilterState FromQuery(IReadOnlyDictionary<string, string> query) => new(
        ParseBool(query.GetValueOrDefault("enabled")),
        NullIfBlank(query.GetValueOrDefault("q")));

    protected override string? GetSearch(ScrobblingFilterState filters) => filters.Search;

    protected override ScrobblingFilterState WithSearch(ScrobblingFilterState filters, string? search) =>
        filters with { Search = search };

    protected override ScrobblingFilterState ClearFilters(ScrobblingFilterState filters) => new();

    protected override void OnSelectionFailed(Exception exception) =>
        Snackbar.Add(string.Format(S["ErrorWithDetails"], exception.Message), K7Severity.Error);

    protected override async Task<bool> CanLoadAsync() =>
        _canScrobble = await FeatureAccess.HasCapabilityAsync(Capability.CanScrobble);

    private string LocalizeProvider(string provider) => provider switch
    {
        nameof(ScrobblerProvider.LastFm) => L["ProviderLastFm"],
        nameof(ScrobblerProvider.ListenBrainz) => L["ProviderListenBrainz"],
        nameof(ScrobblerProvider.Trakt) => L["ProviderTrakt"],
        nameof(ScrobblerProvider.Webhook) => L["ProviderWebhook"],
        _ => provider
    };

    private static bool IsWebhook(UserScrobblerAccountDto account) =>
        account.Provider == nameof(ScrobblerProvider.Webhook);

    private static string GetProviderIcon(string provider) => provider switch
    {
        nameof(ScrobblerProvider.LastFm) => Phosphor.LastfmLogo,
        nameof(ScrobblerProvider.ListenBrainz) => Phosphor.Headphones,
        nameof(ScrobblerProvider.Trakt) => Phosphor.Television,
        nameof(ScrobblerProvider.Webhook) => Phosphor.WebhooksLogo,
        _ => Phosphor.Broadcast
    };

    private string GetAccountName(UserScrobblerAccountDto account) =>
        string.IsNullOrWhiteSpace(account.DisplayName) ? LocalizeProvider(account.Provider) : account.DisplayName;

    private string LocalizeMediaType(string mediaType) => mediaType switch
    {
        nameof(MediaType.Movie) => L["MediaTypeMovie"],
        nameof(MediaType.SerieEpisode) => L["MediaTypeEpisode"],
        nameof(MediaType.MusicTrack) => L["MediaTypeMusic"],
        _ => mediaType
    };

    private string GetMediaTypeNames(UserScrobblerAccountDto account) =>
        string.Join(", ", account.MediaTypes.Select(LocalizeMediaType));

    /// <summary>
    /// Host of the webhook address. The full address is not shown: it often carries a secret token.
    /// </summary>
    private static string? GetDestination(UserScrobblerAccountDto account) =>
        IsWebhook(account)
        && Uri.TryCreate(account.Url?.Trim(), UriKind.Absolute, out var uri)
        && !string.IsNullOrEmpty(uri.Host)
            ? uri.Host
            : null;

    /// <summary>Second line of the list: the service when the account has its own name, then what it receives.</summary>
    private string GetAccountSummary(UserScrobblerAccountDto account)
    {
        var parts = new List<string>(3);
        if (!string.IsNullOrWhiteSpace(account.DisplayName))
            parts.Add(LocalizeProvider(account.Provider));

        var destination = GetDestination(account);
        if (destination is not null)
            parts.Add(destination);

        var mediaTypes = GetMediaTypeNames(account);
        if (mediaTypes.Length > 0)
            parts.Add(mediaTypes);

        return string.Join(" - ", parts);
    }

    private async Task ShowCreateDialog()
    {
        var parameters = new K7DialogParameters<CreateScrobblerAccountDialog>
        {
            { x => x.OnCreated, EventCallback.Factory.Create(this, ReloadAsync) }
        };
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Medium, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<CreateScrobblerAccountDialog>(L["CreateTitle"], parameters, options);
        await dialog.Result;
        await ReloadAsync();
    }

    private async Task ShowEditDialog(UserScrobblerAccountDto account)
    {
        var parameters = new K7DialogParameters<EditScrobblerAccountDialog>
        {
            { x => x.Account, account },
            { x => x.OnSaved, EventCallback.Factory.Create(this, ReloadAsync) }
        };
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Medium, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<EditScrobblerAccountDialog>(L["EditTitle"], parameters, options);
        await dialog.Result;
        await ReloadAsync();
    }

    private async Task ToggleAsync(UserScrobblerAccountDto account, bool enabled)
    {
        await Scrobbling.UpdateAccountAsync(account.Id, new UpdateUserScrobblerAccountRequest
        {
            IsEnabled = enabled,
            IncludeNowPlaying = account.IncludeNowPlaying,
            DisplayName = account.DisplayName,
            MediaTypes = account.MediaTypes
        });
        await ReloadAsync();
    }

    private async Task TestAsync(UserScrobblerAccountDto account)
    {
        try
        {
            var result = await Scrobbling.TestAccountAsync(account.Id);
            if (result.Success)
                Snackbar.Add(L["TestOk"], K7Severity.Success);
            else
                Snackbar.Add(string.Format(L["TestFailedWithError"], DescribeTestError(result)), K7Severity.Error);
        }
        catch (Exception ex)
        {
            Snackbar.Add(ex.Message, K7Severity.Error);
        }
    }

    private string DescribeTestError(ScrobbleTestResultDto result) => result.ErrorCode switch
    {
        ScrobbleErrorCodes.LocalNetworkRefused => L["TestLocalNetworkRefused"],
        ScrobbleErrorCodes.AddressRefused => L["TestAddressRefused"],
        ScrobbleErrorCodes.Unreachable => L["TestUnreachable"],
        _ => result.Error ?? L["TestFail"]
    };

    private async Task ConfirmDeleteAsync(UserScrobblerAccountDto account)
    {
        var name = GetAccountName(account);
        var result = await DialogService.ShowMessageBoxAsync(
            L["DeleteAccountTitle"],
            string.Format(L["DeleteAccountMessage"], name),
            yesText: S["Delete"], danger: true,
            cancelText: S["Cancel"]);

        if (result is not true)
            return;

        try
        {
            await Scrobbling.DeleteAccountAsync(account.Id);
            Snackbar.Add(L["AccountDeleted"], K7Severity.Success);
            await ReloadAfterDeleteAsync([KeyOf(account)]);
        }
        catch (Exception ex)
        {
            Snackbar.Add(ex.Message, K7Severity.Error);
        }
    }

    private async Task ConfirmDeleteSelectedAsync()
    {
        if (SelectedCount == 0 || SelectionBusy)
            return;

        var ids = SelectedKeys.Select(Guid.Parse).ToList();
        var count = ids.Count;
        var result = await DialogService.ShowMessageBoxAsync(
            L["DeleteSelectedTitle"],
            string.Format(L["DeleteSelectedMessage"], count),
            yesText: S["Delete"], danger: true,
            cancelText: S["Cancel"]);

        if (result != true)
            return;

        SelectionBusy = true;
        var failed = 0;
        var deleted = new List<string>();

        try
        {
            foreach (var id in ids)
            {
                try
                {
                    await Scrobbling.DeleteAccountAsync(id);
                    deleted.Add(id.ToString());
                }
                catch
                {
                    failed++;
                }
            }
        }
        finally
        {
            SelectionBusy = false;
        }

        ExitSelectionMode();
        await ReloadAfterDeleteAsync(deleted);

        if (failed == 0)
            Snackbar.Add(string.Format(L["DeleteSelectedSuccess"], count), K7Severity.Success);
        else if (failed == count)
            Snackbar.Add(L["DeleteSelectedError"], K7Severity.Error);
        else
            Snackbar.Add(string.Format(L["DeleteSelectedPartial"], count - failed, failed), K7Severity.Warning);
    }
}
