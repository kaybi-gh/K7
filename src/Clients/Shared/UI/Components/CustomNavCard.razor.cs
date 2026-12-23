using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Dtos.CustomNav;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// The card of a shortcut: in the row of shortcuts, or added to a page. Shows nothing until its
/// target is known.
/// </summary>
public partial class CustomNavCard : IDisposable
{
    [Parameter, EditorRequired] public CustomNavItemDto Item { get; set; } = default!;

    [Parameter] public string Class { get; set; } = "";

    [Inject] private ICustomNavStore Store { get; set; } = default!;
    [Inject] private NavigationManager NavigationManager { get; set; } = default!;
    [Inject] private IStringLocalizer<CustomNavStrings> NavL { get; set; } = default!;

    private string Title =>
        CustomNavHrefHelper.GetTitle(Item, Store.Groups, key => NavL[key], Store.Collections, Store.Playlists);

    private string? ImageUrl =>
        CustomNavHrefHelper.GetCoverPictureId(Item, Store.Groups, Store.Collections, Store.Playlists) is { } id
            ? $"/api/metadata-pictures/{id}?size=Medium"
            : null;

    public void Dispose() => Store.Changed -= OnStoreChanged;

    protected override async Task OnInitializedAsync()
    {
        Store.Changed += OnStoreChanged;
        await Store.EnsureLoadedAsync();
    }

    private void Open() => LibraryGroupBrowseUrlSync.Navigate(
        NavigationManager,
        CustomNavHrefHelper.GetHref(Item, Store.Groups, Store.GeneralPreferences, Store.Collections, Store.Playlists));

    private void OnStoreChanged() => InvokeAsync(StateHasChanged);
}
