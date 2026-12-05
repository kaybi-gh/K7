using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Dtos.Requests;
using K7.Shared.Dtos.Users;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Dialogs;

public partial class AdminLibraryUsersDialog
{
    [Inject] private IUserAdminService K7ServerService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = null!;
    [Parameter] public Guid LibraryId { get; set; }

    private bool _loading = true;
    private bool _saving;
    private List<UserDto> _users = [];
    private HashSet<Guid> _excludedUserIds = [];
    private Dictionary<Guid, List<Guid>> _originalExclusions = new();
    private string _search = "";

    private List<UserDto> FilteredUsers
    {
        get
        {
            var search = _search.Trim();
            if (search.Length == 0)
                return _users;

            return _users
                .Where(u => (GetName(u)?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
                    || (u.Email?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false))
                .ToList();
        }
    }

    protected bool IsSelfExcluded(UserDto user) =>
        user.LibraryExclusions.Any(e => e.LibraryId == LibraryId && e.IsSelfExcluded);

    private string? GetName(UserDto user) =>
        SystemUserLabel.ForUser(user, S) ?? user.UserName ?? user.Email;

    private string GetInitial(UserDto user)
    {
        var name = GetName(user);
        return name is { Length: > 0 } ? name[..1].ToUpperInvariant() : "?";
    }

    protected override async Task OnInitializedAsync()
    {
        try
        {
            _users = await K7ServerService.GetUsersAsync();
            _originalExclusions = _users.ToDictionary(
                u => u.Id,
                u => u.LibraryExclusions.Where(e => e.IsAdminExcluded).Select(e => e.LibraryId).ToList());
            _excludedUserIds = _users
                .Where(u => u.LibraryExclusions.Any(e => e.LibraryId == LibraryId && e.IsAdminExcluded))
                .Select(u => u.Id)
                .ToHashSet();
        }
        catch
        {
            _users = [];
        }
        _loading = false;
    }

    private void ToggleAccess(Guid userId, bool hasAccess)
    {
        if (hasAccess)
            _excludedUserIds.Remove(userId);
        else
            _excludedUserIds.Add(userId);
    }

    private void Cancel() => Dialog.Cancel();

    private async Task Submit()
    {
        _saving = true;
        try
        {
            foreach (var user in _users)
            {
                var wasExcluded = _originalExclusions[user.Id].Contains(LibraryId);
                var isExcluded = _excludedUserIds.Contains(user.Id);

                if (wasExcluded == isExcluded)
                    continue;

                var newExclusions = new List<Guid>(_originalExclusions[user.Id]);
                if (isExcluded)
                    newExclusions.Add(LibraryId);
                else
                    newExclusions.Remove(LibraryId);

                await K7ServerService.UpdateUserLibraryExclusionsAsync(user.Id, new UpdateUserLibraryExclusionsRequest
                {
                    ExcludedLibraryIds = newExclusions
                });
            }

            Dialog.Close(K7DialogResult.Ok(true));
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(L["SaveError"], ex.Message), K7Severity.Error);
        }
        finally
        {
            _saving = false;
        }
    }
}
