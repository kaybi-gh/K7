using System.Globalization;
using K7.Clients.Shared.Enums;
using K7.Clients.Shared.UI.Helpers;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// The place of a grid, a list or a table that waits for its first items. The columns and the
/// heights are those of <see cref="K7VirtualGrid{TItem}"/> and of the lines, so what arrives
/// takes the same place.
/// </summary>
public partial class K7ListSkeleton
{
    private const int MaxTiles = 36;
    private const int TileRows = 3;
    private const int CompactMinFooter = 56;
    private const int CompactRowGap = 8;

    [Parameter] public BrowseViewMode Mode { get; set; } = BrowseViewMode.Grid;
    [Parameter] public int ItemWidth { get; set; } = 160;
    [Parameter] public int Spacing { get; set; } = VirtualGridLayout.DesktopMinSpacing;

    /// <summary>Height of a tile for a width of 1. Null: tiles of <see cref="RowHeight"/>.</summary>
    [Parameter] public float? AspectRatio { get; set; } = 1.5f;
    [Parameter] public MediaCardVariant Variant { get; set; } = MediaCardVariant.Poster;
    [Parameter] public int FooterHeight { get; set; } = 44;
    [Parameter] public int? MaxColumnCount { get; set; }
    [Parameter] public bool SingleColumnOnMobile { get; set; }

    /// <summary>Height of a line.</summary>
    [Parameter] public float RowHeight { get; set; } = 64;
    [Parameter] public int PictureWidth { get; set; } = 48;
    [Parameter] public int PictureHeight { get; set; } = 48;

    /// <summary>Lines drawn when the parent has no height of its own. Else they fill it.</summary>
    [Parameter] public int Rows { get; set; } = 8;

    /// <summary>No padding: inside a list that has its own.</summary>
    [Parameter] public bool Flush { get; set; }
    [Parameter] public string? Class { get; set; }

    private int TileCount => MaxColumnCount is { } max ? Math.Min(max * TileRows, MaxTiles) : MaxTiles;

    private string TilesClass => string.Join(' ', new[]
    {
        AspectRatio is null ? "k7-list-skeleton__tiles--fixed" : null,
        AspectRatio < 1f ? "k7-list-skeleton__tiles--wide" : null,
        SingleColumnOnMobile ? "k7-list-skeleton__tiles--single" : null
    }.Where(name => name is not null));

    private string CssVars
    {
        get
        {
            var gap = AspectRatio is null ? Spacing : Math.Max(Spacing, VirtualGridLayout.DesktopMinSpacing);
            var footer = AspectRatio is null ? 0 : FooterHeight;
            var compactRowGap = (footer == 0 ? 0 : Math.Max(footer, CompactMinFooter)) + CompactRowGap;
            var compactMin = AspectRatio < 1f
                ? VirtualGridLayout.CompactBackdropColumnMin
                : VirtualGridLayout.CompactPosterColumnMin;
            var ratio = 1f / (AspectRatio ?? 1f);

            return string.Create(
                CultureInfo.InvariantCulture,
                $"--tile-width: {ItemWidth}px; --tile-width-compact: {Math.Min(ItemWidth, compactMin)}px; --tile-gap: {gap}px; --tile-row-gap: {footer + gap}px; --tile-row-gap-compact: {compactRowGap}px; --tile-max: {MaxColumnCount ?? 99}; --tile-box: {ratio}; --item-ratio: {MediaCardLayout.CssRatio(Variant)}; --line-height: {RowHeight}px; --line-count: {Rows}; --picture-width: {PictureWidth}px; --picture-height: {PictureHeight}px;");
        }
    }
}
