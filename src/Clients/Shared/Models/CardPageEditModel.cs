using K7.Server.Domain.Enums;
using K7.Shared.CustomNav;
using K7.Shared.Dtos.CustomNav;

namespace K7.Clients.Shared.Models;

/// <summary>The cards of a page while they are being arranged.</summary>
public sealed class CardPageEditModel
{
    public List<CardPageEntryEditModel> Entries { get; set; } = [];

    /// <summary>
    /// Cards the account may not see now, or groups that are out of reach, with their place: they
    /// are not offered, and saving must not forget them.
    /// </summary>
    public List<CardPageKeptEntry> Kept { get; set; } = [];

    public static CardPageEditModel From(CardPageLayoutDto? layout, IReadOnlyCollection<string> cards, IReadOnlySet<string> unavailable)
    {
        var model = new CardPageEditModel();
        var offered = cards.Where(card => !unavailable.Contains(card)).ToHashSet();
        var known = (layout?.Entries ?? []).Select(entry => entry.Card).OfType<string>().Concat(cards);
        string? previous = null;
        foreach (var entry in CardPageCards.Arrange(layout, known))
        {
            if (entry.Card is { } card && !offered.Contains(card))
                model.Kept.Add(new CardPageKeptEntry(previous, entry));
            else
                model.Entries.Add(CardPageEntryEditModel.FromDto(entry));
            previous = KeyOf(entry);
        }

        return model;
    }

    public CardPageLayoutDto ToDto()
    {
        var entries = Entries.Select(entry => entry.ToDto()).ToList();
        foreach (var kept in Kept)
        {
            // After its neighbour, wherever that one went. Without it, the card comes last.
            var index = kept.After is null ? 0 : entries.FindIndex(entry => KeyOf(entry) == kept.After) + 1;
            entries.Insert(kept.After is not null && index == 0 ? entries.Count : index, kept.Entry);
        }

        return new CardPageLayoutDto { Entries = entries };
    }

    /// <summary>Gives each library group what a click on it opens. A group that is not listed follows the server.</summary>
    public void ReadTapActions(IReadOnlyDictionary<Guid, ExploreTapAction> actions)
    {
        foreach (var entry in Entries)
        {
            entry.TapAction = CardPageCards.TryGetGroup(entry.Card, out var groupId) && actions.TryGetValue(groupId, out var action)
                ? action
                : null;
        }
    }

    /// <summary>What was chosen, on top of <paramref name="stored"/>: groups that are out of reach keep theirs.</summary>
    public Dictionary<Guid, ExploreTapAction> WriteTapActions(IReadOnlyDictionary<Guid, ExploreTapAction> stored)
    {
        var actions = new Dictionary<Guid, ExploreTapAction>(stored);
        foreach (var entry in Entries)
        {
            if (!CardPageCards.TryGetGroup(entry.Card, out var groupId))
                continue;

            if (entry.TapAction is { } action)
                actions[groupId] = action;
            else
                actions.Remove(groupId);
        }

        return actions;
    }

    private static string? KeyOf(CardPageEntryDto entry) => entry.Card ?? entry.Item?.Id.ToString();
}

/// <summary><paramref name="After"/> is the key of the entry before it, null when it was the first.</summary>
public sealed record CardPageKeptEntry(string? After, CardPageEntryDto Entry);

public sealed class CardPageEntryEditModel
{
    /// <summary>Key of a card of the page. Null for an added card.</summary>
    public string? Card { get; set; }

    public bool Hidden { get; set; }

    public CustomNavItemEditModel? Item { get; set; }

    /// <summary>What a click opens, for the card of a library group. Null follows the server. Saved apart from the layout.</summary>
    public ExploreTapAction? TapAction { get; set; }

    public static CardPageEntryEditModel FromDto(CardPageEntryDto entry) => new()
    {
        Card = entry.Card,
        Hidden = entry.Hidden,
        Item = entry.Item is { } item ? CustomNavItemEditModel.FromDto(item) : null
    };

    public CardPageEntryDto ToDto() => new() { Card = Card, Hidden = Hidden, Item = Item?.ToDto() };
}
