using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// One review: its author on the page of a title, or the title (<see cref="LeadingContent"/>) on the
/// page of its author.
/// </summary>
public partial class MediaReviewCard
{
    [Inject] private IStringLocalizer<MediaReviewCard> L { get; set; } = default!;

    [Parameter] public string? DisplayName { get; set; }
    [Parameter] public Guid? UserId { get; set; }
    [Parameter] public string? AvatarUrl { get; set; }
    [Parameter] public bool IsFederated { get; set; }
    [Parameter] public string? PeerName { get; set; }
    [Parameter] public double Rating { get; set; }
    [Parameter] public string? Text { get; set; }
    [Parameter] public string? Emoji { get; set; }
    [Parameter] public DateTimeOffset? Created { get; set; }

    /// <summary>No frame and the whole text: the review alone in a dialog.</summary>
    [Parameter] public bool Flat { get; set; }

    /// <summary>A line of a list instead of a card. Needs <see cref="LeadingContent"/>.</summary>
    [Parameter] public bool Row { get; set; }

    /// <summary>Picture of the title, in place of the author.</summary>
    [Parameter] public RenderFragment? LeadingContent { get; set; }

    /// <summary>Shape of <see cref="LeadingContent"/>.</summary>
    [Parameter] public MediaCardVariant LeadingVariant { get; set; } = MediaCardVariant.Poster;

    /// <summary>Name of the title, with <see cref="LeadingContent"/>.</summary>
    [Parameter] public string? Title { get; set; }

    [Parameter] public RenderFragment? Actions { get; set; }

    /// <summary>Hides what may tell the story, the text and the emoji, until the card is pressed.</summary>
    [Parameter] public bool HidesSpoilers { get; set; }

    [Parameter] public EventCallback OnActivate { get; set; }
    [Parameter] public string? ActivateAriaLabel { get; set; }

    private bool _revealed;

    private bool HasRating => Rating > 0;

    private bool HasText => !string.IsNullOrWhiteSpace(Text);

    private bool HasEmoji => !string.IsNullOrWhiteSpace(Emoji);

    private bool IsHidden => HidesSpoilers && !_revealed && (HasText || HasEmoji);

    private bool ShowEmoji => HasEmoji && !IsHidden;

    private bool IsInteractive => IsHidden || OnActivate.HasDelegate;

    private string RootClass =>
        string.Join(' ',
            new[]
            {
                LeadingContent is not null ? "media-review-card--media" : null,
                LeadingContent is null ? null : LeadingVariant switch
                {
                    MediaCardVariant.Backdrop => "media-review-card--backdrop",
                    MediaCardVariant.Cover => "media-review-card--cover",
                    _ => "media-review-card--poster"
                },
                Row ? "media-review-card--row" : null,
                Flat ? "media-review-card--flat" : null,
                HidesSpoilers && HasText ? "media-review-card--spoiler" : null
            }.OfType<string>());

    private string ResolvedDisplayName =>
        string.IsNullOrWhiteSpace(DisplayName) ? L["Anonymous"] : DisplayName;

    private int? RatingValue => HasRating ? (int)Math.Round(Rating) : null;

    private string OriginLabel =>
        IsFederated && !string.IsNullOrWhiteSpace(PeerName) ? PeerName : L["ThisServer"];

    private string RatingLabel => string.Format(L["RatingOutOfTen"], Rating.ToString("N0"));

    private string AvatarInitial => char.ToUpperInvariant(ResolvedDisplayName[0]).ToString();

    protected override void OnParametersSet()
    {
        if (!HidesSpoilers)
            _revealed = false;
    }

    private Task ActivateAsync()
    {
        if (!IsHidden)
            return OnActivate.InvokeAsync();

        _revealed = true;
        return Task.CompletedTask;
    }

    private string FormatRelativeTime(DateTimeOffset created)
    {
        var elapsed = DateTimeOffset.UtcNow - created.ToUniversalTime();
        return elapsed switch
        {
            { TotalMinutes: < 1 } => L["JustNow"],
            { TotalHours: < 1 } => string.Format(L["MinutesAgo"], (int)elapsed.TotalMinutes),
            { TotalDays: < 1 } => string.Format(L["HoursAgo"], (int)elapsed.TotalHours),
            { TotalDays: < 7 } => Count((int)elapsed.TotalDays, "DayAgo", "DaysAgo"),
            { TotalDays: < 30 } => Count((int)(elapsed.TotalDays / 7), "WeekAgo", "WeeksAgo"),
            { TotalDays: < 365 } => Count((int)(elapsed.TotalDays / 30), "MonthAgo", "MonthsAgo"),
            _ => Count((int)(elapsed.TotalDays / 365), "YearAgo", "YearsAgo")
        };

        string Count(int count, string one, string many) =>
            count == 1 ? L[one] : string.Format(L[many], count);
    }
}
