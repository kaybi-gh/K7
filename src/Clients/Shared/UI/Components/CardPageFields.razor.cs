using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Pages.Admin.Dialogs;
using K7.Clients.Shared.UI.Pages.Dialogs;
using K7.Shared.CustomNav;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Entities.Collections;
using K7.Shared.Dtos.Entities.Playlists;
using K7.Shared.Enums;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// Arranges the cards of Explore or My space: their order, the ones that show, added ones,
/// and what a click on a library group opens.
/// The same for the account and for the default of the server.
/// </summary>
public partial class CardPageFields
{
    [Parameter, EditorRequired] public CardPage Page { get; set; }

    [Parameter, EditorRequired] public CardPageEditModel Model { get; set; } = default!;

    [Parameter] public IReadOnlyList<LibraryGroupDto> Groups { get; set; } = [];

    [Parameter] public IReadOnlyList<LiteCollectionDto> Collections { get; set; } = [];

    [Parameter] public IReadOnlyList<LitePlaylistDto> Playlists { get; set; } = [];

    /// <summary>True for the default of the server.</summary>
    [Parameter] public bool Admin { get; set; }

    [Parameter] public bool Disabled { get; set; }

    [Parameter] public EventCallback Changed { get; set; }

    [Parameter] public DiscoveryCardDto? DiscoveryCard { get; set; }

    /// <summary>The look of a card was saved on the server, apart from the arrangement.</summary>
    [Parameter] public EventCallback CardSaved { get; set; }

    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IStringLocalizerFactory Localizers { get; set; } = default!;
    [Inject] private IStringLocalizer<CustomNavStrings> NavL { get; set; } = default!;

    private IReadOnlyList<CardPagePreviewCard> PreviewCards =>
        [.. Model.Entries.Where(entry => !entry.Hidden).Select(Look)];

    private CardPagePreviewCard Look(CardPageEntryEditModel entry)
    {
        if (entry.Item is { } added)
        {
            var item = added.ToDto();
            return new CardPagePreviewCard(
                CustomNavHrefHelper.GetTitle(item, Groups, key => NavL[key], Collections, Playlists),
                CustomNavHrefHelper.ToMenuIcon(CustomNavHrefHelper.GetIcon(item, Groups, Collections, Playlists)),
                CustomNavHrefHelper.GetCardColor(item, Groups) ?? CustomNavHrefHelper.GetInheritedCardColor(item, Groups),
                PictureUrl(CustomNavHrefHelper.GetCoverPictureId(item, Collections, Playlists)),
                IsLine: true);
        }

        if (CardPageCatalog.Find(entry.Card) is { } card)
        {
            var look = entry.Card == CardPageCards.Discover ? DiscoveryCard : null;
            return new CardPagePreviewCard(
                Localizers.Create(card.Texts)[card.TitleKey].Value,
                card.Icon,
                look?.Color ?? card.Tone,
                PictureUrl(look?.PictureId ?? look?.DefaultPictureId),
                IsLine: !card.IsCover);
        }

        return FindGroup(entry) is not { } group
            ? new CardPagePreviewCard("", "folder", "transparent")
            : new CardPagePreviewCard(
                group.Title,
                LibraryGroupIcons.For(group),
                LibraryGroupCardColors.GetCoverHex(group),
                PictureUrl(group.CoverPictureId ?? group.DefaultCoverPictureId));
    }

    private static string? PictureUrl(Guid? pictureId) =>
        pictureId is { } id ? $"/api/metadata-pictures/{id}?size=Small" : null;

    private LibraryGroupDto? FindGroup(CardPageEntryEditModel entry) =>
        CardPageCards.TryGetGroup(entry.Card, out var groupId)
            ? Groups.FirstOrDefault(candidate => candidate.Id == groupId)
            : null;

    private string? Note(CardPageEntryEditModel entry) => entry switch
    {
        { Item: not null } => L["Added"].Value,
        { Card: CardPageCards.Downloads } => L["NativeOnly"].Value,
        _ => null
    };

    private Task ShowAsync(CardPageEntryEditModel entry, bool shown)
    {
        entry.Hidden = !shown;
        return Changed.InvokeAsync();
    }

    private Task RemoveAsync(CardPageEntryEditModel entry)
    {
        Model.Entries.Remove(entry);
        return Changed.InvokeAsync();
    }

    private async Task AddAsync()
    {
        if (await CustomNavItemDialog.EditAsync(DialogService, L["Add"], Groups, Collections, Playlists) is not { } item)
            return;

        Model.Entries.Add(new CardPageEntryEditModel { Item = item });
        await Changed.InvokeAsync();
    }

    private async Task EditAsync(CardPageEntryEditModel entry)
    {
        if (await CustomNavItemDialog.EditAsync(DialogService, L["EditTitle"], Groups, Collections, Playlists, entry.Item) is not { } item)
            return;

        entry.Item = item;
        await Changed.InvokeAsync();
    }

    // The look of a card is the one of the server: an account only chooses what a click opens.
    private bool CanEditCard(CardPageEntryEditModel entry) =>
        FindGroup(entry) is not null || (Admin && entry.Card == CardPageCards.Discover);

    private async Task EditCardAsync(CardPageEntryEditModel entry)
    {
        var group = FindGroup(entry);
        if (Admin)
        {
            if (await ExploreCardDialog.EditAsync(DialogService, L["EditTitle"], group, DiscoveryCard))
                await CardSaved.InvokeAsync();
            return;
        }

        if (group is null
            || await CustomNavItemDialog.EditGroupCardAsync(DialogService, L["EditTitle"], group, entry.TapAction) is not { } card)
            return;

        entry.TapAction = card.TapAction;
        await Changed.InvokeAsync();
    }
}
