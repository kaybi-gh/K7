using System.Text.Json.Serialization.Metadata;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Extensions;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Pages.Admin.Dialogs;
using K7.Clients.Shared.UI.Serialization;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Requests;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

public partial class AdminLibraryGroupsPanel
{
    [Inject] private ILibraryService LibraryService { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    private const string BasePath = "/admin/library-groups";

    /// <summary>Group whose sheet is open. Null shows the list (plus a default sheet on wide screens).</summary>
    [Parameter] public Guid? GroupId { get; set; }

    protected override string ListPath => BasePath;
    protected override string FilterStorageKey => ListFilterKeys.AdminLibraryGroups;
    protected override JsonTypeInfo<AdminLibraryGroupsFilterState> FilterTypeInfo => UiPageFilterJsonContext.Default.AdminLibraryGroupsFilterState;
    protected override AdminLibraryGroupsFilterState DefaultFilters { get; } = new();
    protected override string? OpenKey => GroupId?.ToString();

    protected override string KeyOf(LibraryGroupDto item) => item.Id.ToString();

    protected override PagedListLoader<LibraryGroupDto> CreateLoader(AdminLibraryGroupsFilterState filters)
    {
        var request = new LibraryGroupsPageRequest
        {
            MediaType = filters.MediaType,
            Search = filters.Search
        };
        return new(
            async (number, size) => await LibraryService.GetLibraryGroupsPageAsync(request, number, size),
            KeyOf,
            async groups =>
            {
                var libraries = await LibraryService.GetLibrariesAsync();
                return SettingsListFilters.Apply(groups.Select(g => SettingsListFilters.WithLibraries(g, libraries)), request);
            });
    }

    protected override async Task<LibraryGroupDto?> ReadItemAsync(string key)
    {
        if (ParseGuid(key) is not { } id)
            return null;

        // An older server ignores the id, sends every group, and only the ids of their libraries.
        var page = await LibraryService.GetLibraryGroupsPageAsync(new LibraryGroupsPageRequest { Id = id }, 1, 1);
        var group = page.Items?.FirstOrDefault(g => g.Id == id);
        return group is { Libraries: null }
            ? SettingsListFilters.WithLibraries(group, await LibraryService.GetLibrariesAsync())
            : group;
    }

    protected override IReadOnlyDictionary<string, string?> ToQuery(AdminLibraryGroupsFilterState filters) => new Dictionary<string, string?>
    {
        ["type"] = filters.MediaType?.ToString(),
        ["q"] = filters.Search
    };

    protected override AdminLibraryGroupsFilterState FromQuery(IReadOnlyDictionary<string, string> query) => new(
        ParseEnum<LibraryMediaType>(query.GetValueOrDefault("type")),
        NullIfBlank(query.GetValueOrDefault("q")));

    protected override string? GetSearch(AdminLibraryGroupsFilterState filters) => filters.Search;

    protected override AdminLibraryGroupsFilterState WithSearch(AdminLibraryGroupsFilterState filters, string? search) =>
        filters with { Search = search };

    protected override AdminLibraryGroupsFilterState ClearFilters(AdminLibraryGroupsFilterState filters) => new();

    private void GoToLibraries() => Navigation.NavigateTo("/admin/libraries");

    private async Task OpenEditDialog(LibraryGroupDto group)
    {
        var parameters = new K7DialogParameters
        {
            [nameof(EditLibraryGroupDialog.Group)] = group
        };
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Medium, FullWidth = true, CloseOnEscapeKey = true };

        var dialog = await DialogService.ShowAsync<EditLibraryGroupDialog>(group.Title, parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false })
        {
            await ReloadAsync();
            Snackbar.Add(L["GroupUpdated"], K7Severity.Success);
        }
    }

    private async Task ConfirmDelete(LibraryGroupDto group)
    {
        if (group.LibraryIds.Count > 0)
        {
            Snackbar.Add(L["CannotDeleteNonEmpty"], K7Severity.Warning);
            return;
        }

        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["DeleteConfirmTitle"],
            string.Format(L["DeleteConfirmMessage"], group.Title),
            yesText: S["Delete"],
            noText: S["Cancel"]);

        if (confirmed == true)
        {
            try
            {
                await LibraryService.DeleteLibraryGroupAsync(group.Id);
                await ReloadAfterDeleteAsync([KeyOf(group)]);
                Snackbar.Add(L["GroupDeleted"], K7Severity.Success);
            }
            catch (Exception ex)
            {
                Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
            }
        }
    }

    private static string GetMediaTypeIcon(LibraryMediaType type) => type switch
    {
        LibraryMediaType.Movie => Phosphor.FilmSlate,
        LibraryMediaType.Serie => Phosphor.Television,
        LibraryMediaType.Music => Phosphor.MusicNote,
        _ => Phosphor.Folder
    };

    private static string GetGroupIcon(LibraryGroupDto group) =>
        string.IsNullOrWhiteSpace(group.Icon) ? GetMediaTypeIcon(group.MediaType) : group.Icon;

    private static string? GetCoverUrl(LibraryGroupDto group) =>
        group.CoverPictureId is { } pictureId ? $"/api/metadata-pictures/{pictureId}?size=Medium" : null;

    private string GetLibrariesSummary(LibraryGroupDto group) =>
        group.Libraries is { Count: > 0 } libraries
            ? string.Join(", ", libraries.Select(l => l.Title))
            : L["NoLibraries"];

    private IReadOnlyList<string> GetLibraryBadges(LibraryGroupDto group) =>
        group.LibraryIds.Count > 0
            ? [string.Format(L["BadgeLibraries"], group.LibraryIds.Count)]
            : [];

    private string GetTapActionLabel(ExploreTapAction action) => action switch
    {
        ExploreTapAction.Browse => L["TapActionBrowse"],
        _ => L["TapActionSuggestions"]
    };

    private string GetMediaTypeLabel(LibraryMediaType type) => type switch
    {
        LibraryMediaType.Movie => L["TypeMovies"],
        LibraryMediaType.Serie => L["TypeSeries"],
        LibraryMediaType.Music => L["TypeMusic"],
        _ => type.ToString()
    };
}
