using System.Text.Json;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.CustomNav;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Requests;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using K7.Shared.Json;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Components;

/// <summary>
/// How Explore or My space is arranged for the accounts that did not do it themselves, and what a
/// click on a library group opens. That one is stored with the group.
/// </summary>
public partial class AdminCardPageSettings
{
    private CardPageEditModel _model = new();
    private List<LibraryGroupDto> _groups = [];
    private bool _isLoading = true;
    private bool _loadFailed;
    private bool _saving;
    private bool _hasServerLayout;
    private string _savedLayout = "";
    private readonly SettingsFormTracker<CardPageEditModel> _formTracker = new();

    [Parameter, EditorRequired] public CardPage Page { get; set; }

    [Inject] private IServerPreferencesService ServerPreferences { get; set; } = default!;
    [Inject] private ILibraryService LibraryService { get; set; } = default!;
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

    private async Task SaveTapActionsAsync(IReadOnlyDictionary<Guid, ExploreTapAction> actions)
    {
        for (var i = 0; i < _groups.Count; i++)
        {
            var group = _groups[i];
            if (!actions.TryGetValue(group.Id, out var action) || action == group.ExploreTapAction)
                continue;

            await LibraryService.UpdateLibraryGroupAsync(group.Id, new UpdateLibraryGroupRequest { ExploreTapAction = action });
            _groups[i] = group with { ExploreTapAction = action };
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

        await SaveTapActionsAsync(_model.WriteTapActions(new Dictionary<Guid, ExploreTapAction>()));
        _formTracker.Capture(_model);
        Snackbar.Add(L["SaveSuccess"], K7Severity.Success);
    });

    private Task ResetAsync() => RunAsync(async () =>
    {
        await ServerPreferences.DeleteServerCardPageLayoutAsync(Page);
        if (Page == CardPage.Explore)
            await SaveTapActionsAsync(_groups.ToDictionary(group => group.Id, _ => ExploreTapAction.Suggestions));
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
