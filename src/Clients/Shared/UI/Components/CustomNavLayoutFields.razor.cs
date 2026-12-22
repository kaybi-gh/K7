using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Pages.Dialogs;
using K7.Shared.CustomNav;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Entities.Collections;
using K7.Shared.Dtos.Entities.Playlists;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Components;

public partial class CustomNavLayoutFields
{
    [Parameter, EditorRequired] public CustomNavLayoutEditModel Model { get; set; } = default!;
    [Parameter, EditorRequired] public IReadOnlyList<LibraryGroupDto> Groups { get; set; } = [];
    [Parameter] public IReadOnlyList<LiteCollectionDto> Collections { get; set; } = [];
    [Parameter] public IReadOnlyList<LitePlaylistDto> Playlists { get; set; } = [];
    [Parameter, EditorRequired] public string Description { get; set; } = "";
    [Parameter, EditorRequired] public string EnabledLabel { get; set; } = "";
    [Parameter, EditorRequired] public string ItemsEmpty { get; set; } = "";
    [Parameter] public string? EnabledHint { get; set; }
    [Parameter] public bool Disabled { get; set; }
    [Parameter] public EventCallback Changed { get; set; }

    [Inject] private IK7DialogService DialogService { get; set; } = default!;

    /// <summary>A page or a kind of device the shortcuts can show on.</summary>
    private sealed record PlaceChoice(string Key, string Label, bool Shown, Action<bool> Set);

    private IReadOnlyList<PlaceChoice> PageChoices => Model.Placement == CustomNavPlacement.FeedRow
        ?
        [
            new("home", L["FeedRowScopeHome"], Model.ShowRowOnHome, v => Model.ShowRowOnHome = v),
            new("explore-feeds", L["FeedRowScopeExploreFeeds"], Model.ShowRowOnExploreFeeds, v => Model.ShowRowOnExploreFeeds = v)
        ]
        :
        [
            new("home", L["ScopeHome"], Model.ShowBarOnHome, v => Model.ShowBarOnHome = v),
            new("explore", L["ScopeExplore"], Model.ShowBarOnExplore, v => Model.ShowBarOnExplore = v),
            new("myspace", L["ScopeMySpace"], Model.ShowBarOnMySpace, v => Model.ShowBarOnMySpace = v),
            new("settings", L["ScopeSettings"], Model.ShowBarOnSettings, v => Model.ShowBarOnSettings = v),
            new("media", L["ScopeMedia"], Model.ShowBarOnMedia, v => Model.ShowBarOnMedia = v)
        ];

    // The bar never shows on a phone.
    private IReadOnlyList<PlaceChoice> DeviceChoices =>
    [
        new("desktop", L["DeviceDesktop"], Model.ShowOnDesktop, v => Model.ShowOnDesktop = v),
        .. Model.Placement == CustomNavPlacement.Bar
            ? Array.Empty<PlaceChoice>()
            : [new("phone", L["DevicePhone"], Model.ShowOnPhone, v => Model.ShowOnPhone = v)],
        new("tv", L["DeviceTv"], Model.ShowOnTv, v => Model.ShowOnTv = v)
    ];

    private IReadOnlyList<ButtonGroupOption<CustomNavPlacement>> PlacementOptions =>
    [
        new(CustomNavPlacement.FeedRow, L["PlacementFeedRow"]),
        new(CustomNavPlacement.Bar, L["PlacementBar"])
    ];

    private Task NotifyAsync() => Changed.InvokeAsync();

    private Task OnEnabledChanged(bool value)
    {
        Model.Enabled = value;
        return NotifyAsync();
    }

    private Task OnPlacementChanged(CustomNavPlacement value)
    {
        Model.Placement = value;
        if (value == CustomNavPlacement.Bar)
        {
            Model.ShowOnPhone = false;
            if (!Model.ShowOnDesktop && !Model.ShowOnTv)
                Model.ShowOnDesktop = true;
        }

        return NotifyAsync();
    }

    private Task OnBarShowIconsChanged(bool value)
    {
        Model.BarShowIcons = value;
        return NotifyAsync();
    }

    private Task OnFeedRowTitleChanged(string? value)
    {
        Model.FeedRowTitle = value ?? "";
        return NotifyAsync();
    }

    // Shown nowhere, the shortcuts would be off without saying so: the last place stays.
    private Task ShowOnAsync(IReadOnlyList<PlaceChoice> choices, IReadOnlyList<string> picked)
    {
        if (picked.Count == 0)
            return Task.CompletedTask;

        foreach (var choice in choices)
            choice.Set(picked.Contains(choice.Key));

        return NotifyAsync();
    }

    private Task DeleteItem(CustomNavItemEditModel item)
    {
        Model.Items.Remove(item);
        return NotifyAsync();
    }

    private async Task AddItemAsync()
    {
        var model = await EditItemDialogAsync(null);
        if (model is null)
            return;

        Model.Items.Add(model);
        await NotifyAsync();
    }

    private async Task EditItemAsync(CustomNavItemEditModel item)
    {
        var updated = await EditItemDialogAsync(item);
        if (updated is null)
            return;

        var index = Model.Items.IndexOf(item);
        if (index < 0)
            return;

        Model.Items[index] = updated;
        await NotifyAsync();
    }

    private async Task<CustomNavItemEditModel?> EditItemDialogAsync(CustomNavItemEditModel? initial)
    {
        var parameters = new K7DialogParameters<CustomNavItemDialog>();
        parameters.Add(d => d.Groups, Groups);
        parameters.Add(d => d.Collections, Collections);
        parameters.Add(d => d.Playlists, Playlists);
        if (initial is not null)
            parameters.Add(d => d.InitialModel, initial);

        var dialog = await DialogService.ShowAsync<CustomNavItemDialog>(
            initial is null ? L["AddItem"] : L["EditItem"],
            parameters);
        var result = await dialog.Result;
        return result.Canceled ? null : result.Data as CustomNavItemEditModel;
    }

    // The first shortcuts, by name, for the sketch.
    private IReadOnlyList<string> PreviewItems =>
        [.. Model.Items.Take(CustomNavPreview.MaxShortcuts).Select(GetItemTitle)];

    private string GetItemTitle(CustomNavItemEditModel item) =>
        CustomNavHrefHelper.GetTitle(item.ToDto(), Groups, key => NavL[key], Collections, Playlists);

    private string GetKindLabel(CustomNavItemKind kind) => kind switch
    {
        CustomNavItemKind.LibraryGroup => L["KindLibraryGroup"],
        CustomNavItemKind.LibraryBrowse => L["KindLibraryBrowse"],
        CustomNavItemKind.AppRoute => L["KindAppRoute"],
        CustomNavItemKind.AdminRoute => L["KindAdminRoute"],
        CustomNavItemKind.Collection => L["KindCollection"],
        CustomNavItemKind.Playlist => L["KindPlaylist"],
        CustomNavItemKind.DynamicPlaylist => L["KindPlaylist"],
        _ => kind.ToString()
    };
}
