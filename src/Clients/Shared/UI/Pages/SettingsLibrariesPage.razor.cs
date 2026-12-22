using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Requests;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Pages;

public partial class SettingsLibrariesPage : IDisposable
{
    internal sealed record LibrariesFormState(List<Guid> ExcludedLibraryIds);

    [Inject] private ILibraryService LibraryService { get; set; } = default!;
    [Inject] private IUserPreferencesService PreferencesService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    private bool _loading = true;
    private List<LibraryGroupDto> _groups = [];
    private List<LibraryDto> _libraries = [];
    private HashSet<Guid> _selfExcludedIds = [];
    private readonly SettingsFormTracker<LibrariesFormState> _formTracker = new();
    private readonly SettingsAutoSaveSession<LibrariesFormState> _autoSave;

    public SettingsLibrariesPage()
    {
        _autoSave = new SettingsAutoSaveSession<LibrariesFormState>(
            _formTracker,
            () => _loading ? null : CurrentFormState(),
            PersistAsync,
            work => InvokeAsync(work),
            StateHasChanged,
            ReportError);
    }

    private bool ResetDisabled => !_formTracker.IsDirty(CurrentFormState()) && _selfExcludedIds.Count == 0;

    public void Dispose() => _autoSave.Dispose();

    protected override void OnAfterRender(bool firstRender) => _autoSave.OnAfterRender();

    protected override async Task OnInitializedAsync()
    {
        try
        {
            var groupsTask = LibraryService.GetLibraryGroupsAsync();
            var librariesTask = LibraryService.GetLibrariesAsync();
            var exclusionsTask = PreferencesService.GetSelfLibraryExclusionsAsync();
            await Task.WhenAll(groupsTask, librariesTask, exclusionsTask);
            _groups = groupsTask.Result;
            _libraries = librariesTask.Result;
            _selfExcludedIds = exclusionsTask.Result.ToHashSet();
        }
        catch
        {
            _groups = [];
            _libraries = [];
        }

        _formTracker.Capture(CurrentFormState());
        _loading = false;
    }

    private IEnumerable<LibraryDto> GetLibrariesForGroup(LibraryGroupDto group) =>
        _libraries.Where(l => l.LibraryGroupId == group.Id);

    private LibrariesFormState CurrentFormState() => new(_selfExcludedIds.OrderBy(id => id).ToList());

    private void ToggleLibrary(Guid libraryId, bool exclude)
    {
        if (exclude)
            _selfExcludedIds.Add(libraryId);
        else
            _selfExcludedIds.Remove(libraryId);

        StateHasChanged();
    }

    private Task PersistAsync() =>
        PreferencesService.UpdateSelfLibraryExclusionsAsync(new UpdateSelfLibraryExclusionsRequest
        {
            ExcludedLibraryIds = _selfExcludedIds.ToList()
        });

    private void ReportError(Exception ex) =>
        Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);

    private async Task ResetToDefaultsAsync()
    {
        _selfExcludedIds.Clear();
        await _autoSave.SaveAsync();
    }
}
