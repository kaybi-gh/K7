using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Pages;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// What a click on each category of Explore does, for the account. A category set like the default
/// of the server keeps following it. Saves on its own.
/// </summary>
public partial class ExploreTapActionFields : IDisposable
{
    internal sealed record TapActionState(Guid GroupId, ExploreTapAction Action);
    internal sealed record TapActionsFormState(List<TapActionState> TapActions);

    [Inject] private ILibraryService LibraryService { get; set; } = default!;
    [Inject] private IUserPreferencesService PreferencesService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    private bool _loading = true;
    private List<LibraryGroupDto> _allGroups = [];
    private List<LibraryGroupDto> _groups = [];
    private Dictionary<Guid, ExploreTapAction> _tapActions = [];
    private readonly SettingsFormTracker<TapActionsFormState> _formTracker = new();
    private readonly SettingsAutoSaveSession<TapActionsFormState> _autoSave;

    public ExploreTapActionFields()
    {
        _autoSave = new SettingsAutoSaveSession<TapActionsFormState>(
            _formTracker,
            () => _loading ? null : CurrentFormState(),
            PersistAsync,
            work => InvokeAsync(work),
            StateHasChanged,
            ReportError);
    }

    private IReadOnlyList<ButtonGroupOption<ExploreTapAction>> TapActionOptions =>
    [
        new(ExploreTapAction.Suggestions, L["ExploreTapSuggestions"]),
        new(ExploreTapAction.Browse, L["ExploreTapBrowse"])
    ];

    public void Dispose() => _autoSave.Dispose();

    protected override void OnAfterRender(bool firstRender) => _autoSave.OnAfterRender();

    protected override async Task OnInitializedAsync()
    {
        try
        {
            var groupsTask = LibraryService.GetLibraryGroupsAsync();
            var librariesTask = LibraryService.GetLibrariesAsync();
            var preferencesTask = PreferencesService.GetEffectiveGeneralPreferencesAsync();
            await Task.WhenAll(groupsTask, librariesTask, preferencesTask);

            var used = librariesTask.Result.Select(library => library.LibraryGroupId).ToHashSet();
            _tapActions = groupsTask.Result.ToDictionary(
                group => group.Id,
                group => preferencesTask.Result.ResolveExploreTapAction(group.Id, group.ExploreTapAction));
            _allGroups = groupsTask.Result;
            _groups = [.. groupsTask.Result.Where(group => used.Contains(group.Id))];
        }
        catch
        {
            _groups = [];
        }

        _formTracker.Capture(CurrentFormState());
        _loading = false;
    }

    private ExploreTapAction GetTapAction(Guid groupId) =>
        _tapActions.GetValueOrDefault(groupId, ExploreTapAction.Suggestions);

    private void SetTapAction(Guid groupId, ExploreTapAction action)
    {
        _tapActions[groupId] = action;
        StateHasChanged();
    }

    private TapActionsFormState CurrentFormState() =>
        new([.. _tapActions.OrderBy(pair => pair.Key).Select(pair => new TapActionState(pair.Key, pair.Value))]);

    private async Task PersistAsync()
    {
        var overrides = _allGroups
            .Where(group => GetTapAction(group.Id) != group.ExploreTapAction)
            .ToDictionary(group => group.Id, group => GetTapAction(group.Id));

        if (overrides.Count == 0)
            await PreferencesService.ResetUserGeneralPreferencesAsync();
        else
            await PreferencesService.UpdateUserGeneralPreferencesAsync(new GeneralPreferencesDto { ExploreTapActions = overrides });
    }

    private void ReportError(Exception ex) =>
        Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
}
