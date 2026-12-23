using K7.Shared.Dtos.CustomNav;
using K7.Shared.Enums;

namespace K7.Shared.CustomNav;

/// <summary>
/// The cards K7 puts on the pages an account can arrange, by key: the address of the page a card
/// opens, or the library group it stands for.
/// </summary>
public static class CardPageCards
{
    public const string Discover = "/discover";
    public const string Users = "/users";

    public const string Playlists = "/my-space/playlists";
    public const string Collections = "/my-space/collections";
    public const string Stats = "/my-space/stats";
    public const string Retrospective = "/my-space/retrospective";
    public const string HitParade = "/my-space/hit-parade";
    public const string History = "/my-space/history";
    public const string Reviews = "/my-space/reviews";
    public const string Shares = "/my-space/shares";
    public const string Downloads = "/my-space/downloads";

    /// <summary>More entries than any page has cards.</summary>
    public const int MaxEntries = 300;

    private const string GroupPrefix = "group:";

    public static IReadOnlyList<string> MySpace { get; } =
        [Playlists, Collections, Stats, Retrospective, HitParade, History, Reviews, Shares, Downloads];

    public static string Group(Guid groupId) => $"{GroupPrefix}{groupId}";

    public static bool TryGetGroup(string? card, out Guid groupId)
    {
        groupId = Guid.Empty;
        return card is not null
            && card.StartsWith(GroupPrefix, StringComparison.Ordinal)
            && Guid.TryParse(card.AsSpan(GroupPrefix.Length), out groupId);
    }

    /// <summary>The cards of the page as K7 orders them.</summary>
    public static IReadOnlyList<string> Default(CardPage page, IEnumerable<Guid> libraryGroupIds) =>
        page == CardPage.MySpace ? MySpace : [.. libraryGroupIds.Select(Group), Discover, Users];

    public static bool IsKnown(CardPage page, string? card) => page == CardPage.MySpace
        ? card is not null && MySpace.Contains(card)
        : card is Discover or Users || TryGetGroup(card, out _);

    /// <summary>
    /// The entries of a page in order: the ones of <paramref name="layout"/> whose card is in
    /// <paramref name="cards"/> and the added cards, then the cards the layout does not know.
    /// </summary>
    public static IReadOnlyList<CardPageEntryDto> Arrange(CardPageLayoutDto? layout, IEnumerable<string> cards)
    {
        var left = cards.Distinct().ToList();
        var entries = new List<CardPageEntryDto>();
        foreach (var entry in layout?.Entries ?? [])
        {
            if (entry.Item is not null || (entry.Card is { } card && left.Remove(card)))
                entries.Add(entry);
        }

        entries.AddRange(left.Select(card => new CardPageEntryDto { Card = card }));
        return entries;
    }
}
