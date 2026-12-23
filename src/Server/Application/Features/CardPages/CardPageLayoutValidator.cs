using K7.Server.Application.Features.CustomNav;
using K7.Shared.CustomNav;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Enums;

namespace K7.Server.Application.Features.CardPages;

/// <summary>
/// An entry is either a card of the page, once, or an added card. Internal so it is not registered:
/// it needs the page of the command.
/// </summary>
internal sealed class CardPageLayoutValidator : AbstractValidator<CardPageLayoutDto>
{
    public CardPageLayoutValidator(CardPage page)
    {
        RuleFor(v => v.Entries)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(entries => entries.Count <= CardPageCards.MaxEntries)
            .WithMessage($"At most {CardPageCards.MaxEntries} cards are allowed.")
            .Must(entries => entries.Count(entry => entry.Item is not null) <= CustomNavLimits.MaxItems)
            .WithMessage($"At most {CustomNavLimits.MaxItems} added cards are allowed.")
            .Must(entries => entries.All(entry => entry.Item is null
                ? CardPageCards.IsKnown(page, entry.Card)
                : entry is { Card: null, Hidden: false }))
            .WithMessage("An entry is a card of the page or an added card.")
            .Must(entries => HaveNoDuplicate(entries.Select(entry => entry.Card).OfType<string>()))
            .WithMessage("A card of the page is listed once.")
            .Must(entries => HaveNoDuplicate(entries.Select(entry => entry.Item).OfType<CustomNavItemDto>().Select(item => item.Id)))
            .WithMessage("Added cards have different ids.");
        RuleForEach(v => v.Entries)
            .ChildRules(entry => entry.RuleFor(e => e.Item!)
                .SetValidator(new CustomNavItemValidator())
                .When(e => e.Item is not null));
    }

    private static bool HaveNoDuplicate<T>(IEnumerable<T> values)
    {
        var seen = new HashSet<T>();
        return values.All(seen.Add);
    }
}
