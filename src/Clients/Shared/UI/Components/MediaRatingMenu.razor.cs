using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// "My rating" line of a media menu: the rating reads on the line, the stars (and the review) are
/// in its panel.
/// </summary>
public partial class MediaRatingMenu
{
    private int? _value;
    private Guid _loadedFor;

    [Inject] private IUserRatingSync Ratings { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IStringLocalizer<MediaReviewDialog> ReviewDialogL { get; set; } = default!;

    [Parameter, EditorRequired] public Guid MediaId { get; set; }

    /// <summary>The rating the page knows. One given since then wins.</summary>
    [Parameter] public int? Value { get; set; }

    [Parameter] public string? MediaTitle { get; set; }

    [Parameter] public bool ShowReview { get; set; }

    protected override void OnParametersSet()
    {
        if (MediaId == _loadedFor)
            return;

        _loadedFor = MediaId;
        _value = Ratings.TryGet(MediaId, out var latest) ? latest : Value;
    }

    private Task OpenReviewDialogAsync() =>
        MediaReviewDialogHelper.OpenAsync(DialogService, ReviewDialogL, MediaId, MediaTitle);
}
