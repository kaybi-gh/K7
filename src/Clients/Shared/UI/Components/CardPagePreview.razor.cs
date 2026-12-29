using K7.Clients.Shared.Helpers;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// One card of the sketch. <paramref name="Tone"/> is its color, <paramref name="ImageUrl"/> the
/// picture of a large card, <paramref name="IsLine"/> a page or an added card.
/// </summary>
public sealed record CardPagePreviewCard(string Title, string Icon, string Tone, string? ImageUrl = null, bool IsLine = false);

/// <summary>
/// A small drawing of a page of cards, shown next to its settings: the visible cards in their order
/// and on the same rows as the page of a wide screen.
/// </summary>
public partial class CardPagePreview
{
    [Parameter, EditorRequired] public IReadOnlyList<CardPagePreviewCard> Cards { get; set; } = [];

    /// <summary>What the drawing is, for assistive technologies.</summary>
    [Parameter] public string? AriaLabel { get; set; }

    [Inject] private IK7ServerService ApiClient { get; set; } = default!;

    private string? ImageOf(CardPagePreviewCard card) =>
        string.IsNullOrEmpty(card.ImageUrl) ? null : MediaPictureUrlHelper.ToDisplayUrl(ApiClient, card.ImageUrl);

    private static string StyleOf(CardPagePreviewCard card, int perRow) => card.IsLine
        ? $"--card-span:{6 / perRow};--card-tone:{CardTones.Tile(card.Tone)};--card-icon-color:{CardTones.Icon(card.Tone)}"
        : $"--card-span:{6 / perRow};--card-tone:{CardTones.Cover(card.Tone)}";
}
