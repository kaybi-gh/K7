using System.Text.Json;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.CustomNav;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Requests;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using K7.Shared.Json;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Components;

/// <summary>
/// How Explore or My space is arranged for the accounts that did not do it themselves, and how the
/// large cards of Explore look. The dialog of a card saves its look at once, apart from the arrangement.
/// </summary>
public partial class AdminCardPageSettings
{
    private CardPageEditModel _model = new();
    private List<LibraryGroupDto> _groups = [];
    private DiscoveryCardDto? _discoveryCard;
    private bool _isLoading = true;
    private bool _loadFailed;
    private bool _saving;
    private bool _hasServerLayout;
    private string _savedLayout = "";
    private readonly SettingsFormTracker<CardPageEditModel> _formTracker = new();

    [Parameter, EditorRequired] public CardPage Page { get; set; }

    [Inject] private IServerPreferencesService ServerPreferences { get; set; } = default!;
    [Inject] private ILibraryService LibraryService { get; set; } = default!;
    [Inject] private IDiscoveryService DiscoveryService { get; set; } = default!;
    [Inject] private ICustomNavStore CustomNavStore { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    private bool IsDirty => _formTracker.IsDirty(_model);

    private bool HasServerTapActions =>
        Page == CardPage.Explore && _groups.Exists(group => group.ExploreTapAction != ExploreTapAction.Suggestions);

    protected override Task OnInitializedAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        _isLoading = true;
        _loadFailed = false;
        try
        {
            var groups = LibraryService.GetLibraryGroupsAsync();
            await Task.WhenAll(groups, CustomNavStore.ReloadAsync());
            _groups = await groups;
            if (Page == CardPage.Explore)
                _discoveryCard = await DiscoveryService.GetDiscoveryCardAsync();
            Show(await ServerPreferences.GetServerCardPageLayoutAsync(Page));
        }
        catch
        {
            _loadFailed = true;
        }
        finally
        {
            _isLoading = false;
        }
    }

    // What the dialog of a card saved. An arrangement being edited stays as it is.
    private Task ReloadCardsAsync() => RunAsync(async () =>
    {
        _groups = await LibraryService.GetLibraryGroupsAsync();
        _discoveryCard = await DiscoveryService.GetDiscoveryCardAsync();

        var actions = _groups.ToDictionary(group => group.Id, group => group.ExploreTapAction);
        var saved = _formTracker.Restore();
        saved.ReadTapActions(actions);
        _formTracker.Capture(saved);
        _model.ReadTapActions(actions);
        Snackbar.Add(L["CardSaved"], K7Severity.Success);
    });

    private void Show(CardPageLayoutDto? layout)
    {
        _hasServerLayout = layout is not null;
        _model = CardPageEditModel.From(
            layout,
            CardPageCards.Default(Page, _groups.Select(group => group.Id)),
            new HashSet<string>());
        _model.ReadTapActions(_groups.ToDictionary(group => group.Id, group => group.ExploreTapAction));
        _savedLayout = Serialize(_model.ToDto());
        _formTracker.Capture(_model);
    }

    private static string Serialize(CardPageLayoutDto layout) =>
        JsonSerializer.Serialize(layout, K7JsonContext.Default.CardPageLayoutDto);

    private async Task ResetTapActionsAsync()
    {
        for (var i = 0; i < _groups.Count; i++)
        {
            var group = _groups[i];
            if (group.ExploreTapAction == ExploreTapAction.Suggestions)
                continue;

            await LibraryService.UpdateLibraryGroupAsync(group.Id, new UpdateLibraryGroupRequest { ExploreTapAction = ExploreTapAction.Suggestions });
            _groups[i] = group with { ExploreTapAction = ExploreTapAction.Suggestions };
        }
    }

    private void CancelChanges() => _model = _formTracker.Restore();

    private Task SaveAsync() => RunAsync(async () =>
    {
        var layout = _model.ToDto();
        var serialized = Serialize(layout);
        if (serialized != _savedLayout)
        {
            await ServerPreferences.UpdateServerCardPageLayoutAsync(Page, layout);
            _savedLayout = serialized;
            _hasServerLayout = true;
        }

        _formTracker.Capture(_model);
        Snackbar.Add(L["SaveSuccess"], K7Severity.Success);
    });

    private Task ResetAsync() => RunAsync(async () =>
    {
        await ServerPreferences.DeleteServerCardPageLayoutAsync(Page);
        if (Page == CardPage.Explore)
            await ResetTapActionsAsync();
        Show(null);
        Snackbar.Add(L["ResetSuccess"], K7Severity.Success);
    });

    private async Task RunAsync(Func<Task> work)
    {
        _saving = true;
        try
        {
            await work();
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
        finally
        {
            _saving = false;
        }
    }
}
