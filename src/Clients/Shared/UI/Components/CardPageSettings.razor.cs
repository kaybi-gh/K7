using System.Text.Json;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.CustomNav;
using K7.Shared.Dtos;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Entities;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using K7.Shared.Json;
using K7.Shared.Theming;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// How the account arranges Explore or My space, and what a click on a library group opens for it.
/// Both are saved apart: choosing a click does not make the arrangement personal. Saves on its own.
/// </summary>
public partial class CardPageSettings : IDisposable
{
    private CardPageEditModel _model = new();
    private List<LibraryGroupDto> _groups = [];
    private HashSet<string> _unavailable = [];
    private DiscoveryCardDto? _discoveryCard;
    private string _savedLayout = "";
    private Dictionary<Guid, ExploreTapAction> _savedTapActions = [];
    private bool _isLoading = true;
    private bool _loadFailed;
    private bool _hasOwnLayout;
    private readonly SettingsFormTracker<CardPageEditModel> _formTracker = new();
    private readonly SettingsAutoSaveSession<CardPageEditModel> _autoSave;

    public CardPageSettings()
    {
        _autoSave = new SettingsAutoSaveSession<CardPageEditModel>(
            _formTracker,
            () => _isLoading || _loadFailed ? null : _model,
            PersistAsync,
            work => InvokeAsync(work),
            StateHasChanged,
            ReportError);
    }

    [Parameter, EditorRequired] public CardPage Page { get; set; }

    [Inject] private IUserPreferencesService PreferencesService { get; set; } = default!;
    [Inject] private ILibraryService LibraryService { get; set; } = default!;
    [Inject] private ICustomNavStore CustomNavStore { get; set; } = default!;
    [Inject] private IDiscoveryService DiscoveryService { get; set; } = default!;
    [Inject] private ISocialUserService SocialUserService { get; set; } = default!;
    [Inject] private IFeatureAccessService FeatureAccess { get; set; } = default!;
    [Inject] private IMediaSharingAccess SharingAccess { get; set; } = default!;
    [Inject] private IRetrospectiveService RetrospectiveService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    private bool HasOwnChoice => _hasOwnLayout || _savedTapActions.Count > 0;

    private string Title => NavigationL[Page.ToString()];

    private SettingOverrides? Overrides => SettingOverrides.For(
        HasOwnChoice, AppearanceChoices.Whole(CardPageCatalog.SettingName(Page)), ResetAsync);

    public void Dispose() => _autoSave.Dispose();

    protected override void OnAfterRender(bool firstRender) => _autoSave.OnAfterRender();

    protected override Task OnInitializedAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        _isLoading = true;
        _loadFailed = false;
        try
        {
            var groups = LibraryService.GetLibraryGroupsAsync();
            var unavailable = ReadUnavailableAsync();
            // The lists of the dialog, with what was created since the app started.
            await Task.WhenAll(groups, unavailable, CustomNavStore.ReloadAsync());
            _groups = await groups;
            _unavailable = await unavailable;
            _discoveryCard = await ReadDiscoveryCardAsync();
            await ReadLayoutAsync();
            _hasOwnLayout = await PreferencesService.UserSettingExistsAsync(CardPageCatalog.PreferenceKey(Page));
        }
        catch
        {
            // An empty list would save as the choice of the account.
            _loadFailed = true;
        }
        finally
        {
            _isLoading = false;
        }
    }

    // Only for the preview: the settings open without it.
    private async Task<DiscoveryCardDto?> ReadDiscoveryCardAsync()
    {
        if (Page != CardPage.Explore || _unavailable.Contains(CardPageCards.Discover))
            return null;

        try
        {
            return await DiscoveryService.GetDiscoveryCardAsync();
        }
        catch
        {
            return null;
        }
    }

    private async Task ReadLayoutAsync()
    {
        _model = CardPageEditModel.From(
            await PreferencesService.GetCardPageLayoutAsync(Page),
            CardPageCards.Default(Page, _groups.Select(group => group.Id)),
            _unavailable);
        _savedTapActions = Page == CardPage.Explore
            ? (await PreferencesService.GetEffectiveGeneralPreferencesAsync()).ExploreTapActions
            : [];
        _model.ReadTapActions(_savedTapActions);
        _savedLayout = Serialize(_model.ToDto());
        _formTracker.Capture(_model);
    }

    private static string Serialize(CardPageLayoutDto layout) =>
        JsonSerializer.Serialize(layout, K7JsonContext.Default.CardPageLayoutDto);

    /// <summary>The cards the page does not show to this account. One that cannot be checked is offered.</summary>
    private async Task<HashSet<string>> ReadUnavailableAsync()
    {
        (string Card, Func<Task<bool>> IsAvailable)[] checks = Page == CardPage.Explore
            ?
            [
                (CardPageCards.Discover, async () => (await DiscoveryService.GetDiscoveryAvailabilityAsync()).DiscoverEnabled),
                (CardPageCards.Users, async () => (await SocialUserService.GetSocialDiscoveryStateAsync()).ShowDirectory)
            ]
            :
            [
                (CardPageCards.Retrospective, async () => (await RetrospectiveService.GetRetrospectiveAvailabilityAsync()).Enabled),
                (CardPageCards.HitParade, async () => (await LibraryService.GetLibrariesAsync()).Any(library => library.MediaType == LibraryMediaType.Music)),
                (CardPageCards.Reviews, () => FeatureAccess.HasCapabilityAsync(Capability.CanRate)),
                (CardPageCards.Shares, async () => await SharingAccess.GetAsync() is { Enabled: true, CanShare: true } || SharingAccess.LastFetchFailed)
            ];

        var results = await Task.WhenAll(checks.Select(async check =>
        {
            try
            {
                return (check.Card, Available: await check.IsAvailable());
            }
            catch
            {
                return (check.Card, Available: true);
            }
        }));
        return [.. results.Where(result => !result.Available).Select(result => result.Card)];
    }

    private async Task PersistAsync()
    {
        var layout = _model.ToDto();
        var serialized = Serialize(layout);
        if (serialized != _savedLayout)
        {
            await PreferencesService.UpdateCardPageLayoutAsync(Page, layout);
            _savedLayout = serialized;
            _hasOwnLayout = true;
        }

        // A click set like the default of the server is still a choice: it stays when the default moves.
        var tapActions = _model.WriteTapActions(_savedTapActions);
        if (tapActions.Count != _savedTapActions.Count || tapActions.Except(_savedTapActions).Any())
        {
            if (tapActions.Count == 0)
                await PreferencesService.ResetUserGeneralPreferencesAsync();
            else
                await PreferencesService.UpdateUserGeneralPreferencesAsync(new GeneralPreferencesDto { ExploreTapActions = tapActions });
            _savedTapActions = tapActions;
        }
    }

    private Task ResetAsync() => _autoSave.RunAsync(async () =>
    {
        await PreferencesService.ResetCardPageLayoutAsync(Page);
        if (Page == CardPage.Explore)
            await PreferencesService.ResetUserGeneralPreferencesAsync();
        await ReadLayoutAsync();
        _hasOwnLayout = false;
        Snackbar.Add(L["ResetSuccess"], K7Severity.Success);
    });

    private void ReportError(Exception ex) =>
        Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
}
