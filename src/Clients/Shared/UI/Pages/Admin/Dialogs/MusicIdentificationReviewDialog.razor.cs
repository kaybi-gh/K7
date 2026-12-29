using System.Globalization;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Diagnostics;
using K7.Shared.Dtos.Requests;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Pages.Admin.Dialogs;

/// <summary>
/// Lets an administrator settle a music album identification: pick one of the provider
/// candidates, or keep the local description.
/// </summary>
public partial class MusicIdentificationReviewDialog
{
    /// <summary>Provider whose release-group ids the review candidates carry.</summary>
    public const string CandidateProvider = "musicbrainz";

    private bool _isSubmitting;

    [Inject] private IMediaService MediaService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private IStringLocalizer<AdminDiagnosticsPanel> PanelL { get; set; } = default!;

    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = default!;

    [Parameter, EditorRequired]
    public Guid AlbumId { get; set; }

    [Parameter, EditorRequired]
    public MusicIdentificationReviewDto Review { get; set; } = default!;

    /// <summary>Localized label of a review reason, shared with the diagnostics table.</summary>
    public static string GetReasonLabel(
        IStringLocalizer<AdminDiagnosticsPanel> localizer,
        MusicIdentificationReviewReason reason) => reason switch
        {
            MusicIdentificationReviewReason.NoMatch => localizer["ReviewReason_NoMatch"],
            MusicIdentificationReviewReason.AmbiguousMatch => localizer["ReviewReason_AmbiguousMatch"],
            MusicIdentificationReviewReason.UnconfirmedMatch => localizer["ReviewReason_UnconfirmedMatch"],
            MusicIdentificationReviewReason.TagsAndFolderDisagree => localizer["ReviewReason_TagsAndFolderDisagree"],
            _ => reason.ToString()
        };

    internal static string GetCandidateTitle(IStringLocalizer<MusicIdentificationReviewDialog> localizer, MusicIdentificationCandidateDto candidate) =>
        string.IsNullOrWhiteSpace(candidate.Title) ? localizer["UnknownTitle"] : candidate.Title;

    internal static string GetCandidateMeta(IStringLocalizer<MusicIdentificationReviewDialog> localizer, MusicIdentificationCandidateDto candidate)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(candidate.ArtistName))
            parts.Add(candidate.ArtistName);
        if (candidate.Year is { } year)
            parts.Add(year.ToString(CultureInfo.CurrentCulture));
        if (candidate.TrackCount is { } trackCount)
            parts.Add(string.Format(localizer["CandidateTrackCount"], trackCount));
        parts.Add(string.Format(localizer["CandidateScore"], FormatScore(candidate.Score)));

        return string.Join(" - ", parts);
    }

    private static string FormatScore(double score) =>
        Math.Clamp(score, 0d, 1d).ToString("P0", CultureInfo.CurrentCulture);

    private string GetReasonLabel() => GetReasonLabel(PanelL, Review.Reason);

    private string? GetConfidenceSummary()
    {
        if (Review.Confidence is not { } confidence)
            return null;

        var confidenceLabel = confidence switch
        {
            MusicIdentificationConfidence.None => L["Confidence_None"].Value,
            MusicIdentificationConfidence.Low => L["Confidence_Low"].Value,
            MusicIdentificationConfidence.Medium => L["Confidence_Medium"].Value,
            MusicIdentificationConfidence.High => L["Confidence_High"].Value,
            _ => confidence.ToString()
        };

        return Review.Score is { } score
            ? string.Format(L["ConfidenceAndScore"], confidenceLabel, FormatScore(score))
            : string.Format(L["ConfidenceOnly"], confidenceLabel);
    }

    private string GetCandidateTitle(MusicIdentificationCandidateDto candidate) => GetCandidateTitle(L, candidate);

    private string GetCandidateMeta(MusicIdentificationCandidateDto candidate) => GetCandidateMeta(L, candidate);

    private Task UseCandidateAsync(MusicIdentificationCandidateDto candidate) =>
        SubmitAsync(
            MusicIdentificationReviewOutcome.CandidateApplied,
            () => MediaService.ReidentifyMediaAsync(
                AlbumId,
                new ReidentifyMediaRequest
                {
                    SelectedProvider = CandidateProvider,
                    SelectedExternalId = candidate.ExternalId
                }));

    private Task KeepLocalAsync() =>
        SubmitAsync(
            MusicIdentificationReviewOutcome.KeptLocal,
            () => MediaService.KeepLocalMusicAlbumIdentificationAsync(AlbumId));

    private async Task SubmitAsync(MusicIdentificationReviewOutcome outcome, Func<Task> action)
    {
        if (_isSubmitting)
            return;

        _isSubmitting = true;
        try
        {
            await action();
            Dialog.Close(K7DialogResult.Ok(outcome));
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(L["ActionError"], ex.Message), K7Severity.Error);
            _isSubmitting = false;
        }
    }

    private void Cancel() => Dialog.Cancel();
}

/// <summary>
/// What the administrator decided in <see cref="MusicIdentificationReviewDialog"/>.
/// </summary>
public enum MusicIdentificationReviewOutcome
{
    CandidateApplied,
    KeptLocal
}
