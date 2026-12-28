using System.Globalization;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// One bar cut into the shares of a whole, with its legend. Four colours, then a neutral one for
/// the fifth share: past that, the smallest go together under <see cref="OthersLabel"/>. The value
/// of a share shows on hover and on focus.
/// </summary>
public partial class K7ShareBar
{
    private const int MaxParts = 5;
    private const int NeutralTone = 5;

    private List<PartView> _parts = [];

    [Parameter, EditorRequired] public IReadOnlyList<ShareItem> Items { get; set; } = [];

    /// <summary>Name of the smallest shares put together. They are left out when it is empty.</summary>
    [Parameter] public string OthersLabel { get; set; } = "";

    /// <summary>How a value reads, before its percentage. The percentage alone when there is none.</summary>
    [Parameter] public Func<double, string>? ValueText { get; set; }

    [Parameter] public string Class { get; set; } = "";

    protected override void OnParametersSet()
    {
        var items = Items.Where(i => i.Value > 0).OrderByDescending(i => i.Value).ToList();
        if (items.Count > MaxParts)
        {
            var others = items.Skip(MaxParts - 1).Sum(i => i.Value);
            items = string.IsNullOrEmpty(OthersLabel)
                ? items.Take(MaxParts).ToList()
                : [.. items.Take(MaxParts - 1), new ShareItem(OthersLabel, others)];
        }

        var total = items.Sum(i => i.Value);
        var before = 0d;
        _parts = [];
        foreach (var item in items)
        {
            var percent = FormatPercent(item.Value / total);
            _parts.Add(new PartView(
                item.Label,
                item.FlagCountryCode,
                item.Tone ?? Math.Min(_parts.Count + 1, NeutralTone),
                item.Value.ToString("0.###", CultureInfo.InvariantCulture),
                percent,
                ValueText is null ? percent : $"{ValueText(item.Value)}, {percent}",
                (before + (item.Value / 2)) / total));
            before += item.Value;
        }
    }

    /// <summary>A share that rounds to nothing is still there.</summary>
    private static string FormatPercent(double share) =>
        share < 0.01
            ? "< " + 0.01.ToString("P0", CultureInfo.CurrentCulture)
            : share.ToString("P0", CultureInfo.CurrentCulture);

    private sealed record PartView(
        string Label,
        string? FlagCountryCode,
        int Tone,
        string Weight,
        string Detail,
        string Text,
        double Position);
}
