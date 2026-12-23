using K7.Clients.Shared.Helpers;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>One card of the sketch. <paramref name="Tone"/> is a CSS color, <paramref name="ImageUrl"/> the picture behind it.</summary>
public sealed record CardPagePreviewCard(string Title, string Icon, string Tone, string? ImageUrl = null);

/// <summary>
/// A small drawing of a page of cards, shown next to its settings: the visible cards in their order.
/// </summary>
public partial class CardPagePreview
{
    [Parameter, EditorRequired] public IReadOnlyList<CardPagePreviewCard> Cards { get; set; } = [];

    /// <summary>What the drawing is, for assistive technologies.</summary>
    [Parameter] public string? AriaLabel { get; set; }

    [Inject] private IK7ServerService ApiClient { get; set; } = default!;

    private string? ImageOf(CardPagePreviewCard card) =>
        string.IsNullOrEmpty(card.ImageUrl) ? null : MediaPictureUrlHelper.ToDisplayUrl(ApiClient, card.ImageUrl);

    private string StyleOf(CardPagePreviewCard card) =>
        ImageOf(card) is { } image ? $"--card-tone:{card.Tone};--card-image:url('{image}')" : $"--card-tone:{card.Tone}";
}
