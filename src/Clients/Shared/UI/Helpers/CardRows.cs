namespace K7.Clients.Shared.UI.Helpers;

/// <summary>
/// How the cards of Explore and My space share the rows of a wide screen: three to a row, and rows
/// of two when it does not divide, so no card is ever left alone on its row unless it is the only one.
/// </summary>
public static class CardRows
{
    private const int PerRow = 3;

    /// <summary>Cards in the row of each large card. The rows of two come first.</summary>
    public static IReadOnlyList<int> Covers(int count) => [.. Lines(count).Reverse()];

    /// <summary>Cards in the row of each line. The rows of two come last.</summary>
    public static IReadOnlyList<int> Lines(int count)
    {
        if (count <= 1)
            return [.. Enumerable.Repeat(1, count)];

        var pairs = (PerRow - count % PerRow) % PerRow;
        return [.. Enumerable.Repeat(PerRow, count - pairs * 2), .. Enumerable.Repeat(2, pairs * 2)];
    }

    /// <summary>
    /// Under large cards, lines take the width of the cards just above and leave the rest of their
    /// row empty. Without any, they fill their rows.
    /// </summary>
    public static IReadOnlyList<int> LinesUnder(int covers, int count) =>
        covers == 0 ? Lines(count) : [.. Enumerable.Repeat(Covers(covers)[^1], count)];

    public static string CellClass(int perRow) => $"card-rows__cell card-rows__cell--{perRow}";
}
