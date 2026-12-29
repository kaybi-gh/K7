using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Server.Domain.Enums;
using K7.Shared.Diagnostics;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>How the diagnostics pages name, draw and repair an issue.</summary>
internal static class DiagnosticIssueText
{
    public static string Label(IStringLocalizer<AdminDiagnosticsPanel> localizer, DiagnosticIssue issue) =>
        localizer[DiagnosticIssueTaxonomy.Canonicalize(issue) switch
        {
            DiagnosticIssue.OrphanFile => "OrphanFiles",
            var value => value.ToString()
        }];

    /// <summary>What the issue changes, or what to do about it.</summary>
    public static string Hint(IStringLocalizer<AdminDiagnosticsPanel> localizer, DiagnosticIssue issue) =>
        localizer[$"Hint_{DiagnosticIssueTaxonomy.Canonicalize(issue)}"];

    public static string Icon(DiagnosticIssue issue) => DiagnosticIssueTaxonomy.Canonicalize(issue) switch
    {
        DiagnosticIssue.InaccessiblePath => Phosphor.FolderSimpleDashed,
        DiagnosticIssue.OrphanFile => Phosphor.FileDashed,
        DiagnosticIssue.MissingFileMetadata => Phosphor.FileMagnifyingGlass,
        DiagnosticIssue.MissingExternalId => Phosphor.Fingerprint,
        DiagnosticIssue.MusicIdentificationReview => Phosphor.VinylRecord,
        DiagnosticIssue.DuplicateExternalId => Phosphor.Copy,
        DiagnosticIssue.SuspectedDuplicateMedia => Phosphor.CopySimple,
        DiagnosticIssue.MissingMetadata => Phosphor.Tag,
        DiagnosticIssue.MissingPictures => Phosphor.Image,
        DiagnosticIssue.StaleMetadata => Phosphor.ClockCounterClockwise,
        DiagnosticIssue.MissingMembers => Phosphor.UsersThree,
        DiagnosticIssue.MissingHlsSegments => Phosphor.Rows,
        DiagnosticIssue.MissingChapters => Phosphor.ListNumbers,
        DiagnosticIssue.MissingThemeSong => Phosphor.MusicNotes,
        DiagnosticIssue.MissingIntroOutro => Phosphor.SkipForward,
        DiagnosticIssue.MissingAudioAnalysis => Phosphor.Waveform,
        _ => Phosphor.WarningCircle
    };

    /// <summary>error, warning or info: the end of the CSS class that colors the icon.</summary>
    public static string Tone(DiagnosticIssue issue) =>
        DiagnosticIssueTaxonomy.GetSeverity(DiagnosticIssueTaxonomy.Canonicalize(issue)) switch
        {
            DiagnosticSeverity.Error => "error",
            DiagnosticSeverity.Info => "info",
            _ => "warning"
        };

    /// <summary>The issue can be settled entry by entry on its own page.</summary>
    public static bool IsDecided(DiagnosticIssue issue) =>
        issue is DiagnosticIssue.DuplicateExternalId or DiagnosticIssue.MusicIdentificationReview;

    public static DiagnosticFixAction? FixAction(DiagnosticIssue issue) => DiagnosticIssueTaxonomy.Canonicalize(issue) switch
    {
        DiagnosticIssue.MissingExternalId => DiagnosticFixAction.AutoReidentifyMetadata,
        DiagnosticIssue.MissingPictures or DiagnosticIssue.MissingMetadata or DiagnosticIssue.StaleMetadata
            or DiagnosticIssue.MissingMembers => DiagnosticFixAction.RefreshMetadata,
        DiagnosticIssue.MissingAudioAnalysis => DiagnosticFixAction.AnalyzeMusicTrackAudio,
        DiagnosticIssue.MissingFileMetadata => DiagnosticFixAction.ExtractFileMetadata,
        DiagnosticIssue.MissingHlsSegments => DiagnosticFixAction.ComputeHlsSegments,
        DiagnosticIssue.MissingChapters => DiagnosticFixAction.ExtractChapters,
        DiagnosticIssue.MissingThemeSong => DiagnosticFixAction.ExtractSerieThemeSong,
        DiagnosticIssue.MissingIntroOutro => DiagnosticFixAction.DetectMediaSegments,
        DiagnosticIssue.OrphanFile => DiagnosticFixAction.RetryCreateMedia,
        DiagnosticIssue.DuplicateExternalId => DiagnosticFixAction.MergeDuplicateExternalIds,
        DiagnosticIssue.SuspectedDuplicateMedia => DiagnosticFixAction.MergeNamedDuplicates,
        _ => null
    };

    public static string FixLabel(IStringLocalizer<AdminDiagnosticsPanel> localizer, DiagnosticFixAction action) => localizer[action switch
    {
        DiagnosticFixAction.AutoReidentifyMetadata => "ActionReidentify",
        DiagnosticFixAction.RefreshMetadata => "ActionRefresh",
        DiagnosticFixAction.AnalyzeMusicTrackAudio => "ActionAnalyzeAudio",
        DiagnosticFixAction.ExtractFileMetadata => "ActionExtract",
        DiagnosticFixAction.ComputeHlsSegments => "ActionHls",
        DiagnosticFixAction.ExtractChapters => "ActionExtractChapters",
        DiagnosticFixAction.ExtractSerieThemeSong => "ActionExtractThemeSong",
        DiagnosticFixAction.DetectMediaSegments => "ActionDetectIntroOutro",
        DiagnosticFixAction.RetryCreateMedia => "ActionRetryCreateMedia",
        _ => "ActionMergeDuplicates"
    }];

    /// <summary>Says what a repair of the whole issue does, and asks before it starts.</summary>
    public static async Task<bool> ConfirmFixAllAsync(
        IK7DialogService dialogs,
        IStringLocalizer<AdminDiagnosticsPanel> localizer,
        IStringLocalizer<SharedResource> shared,
        DiagnosticIssue issue,
        int count,
        string? libraryTitle)
    {
        if (FixAction(issue) is not { } action)
            return false;

        var detail = localizer[$"ConfirmBulkFixDetail_{DiagnosticIssueTaxonomy.Canonicalize(issue)}"];
        var message = localizer[action == DiagnosticFixAction.MergeDuplicateExternalIds
            ? "ConfirmBulkFixMessage_MergeDuplicates"
            : "ConfirmBulkFixMessage"];
        return await dialogs.ShowMessageBoxAsync(
            localizer["ConfirmBulkFixTitle"],
            string.Format(
                message,
                count,
                Label(localizer, issue),
                FixLabel(localizer, action),
                libraryTitle ?? localizer["AllLibraries"],
                detail.ResourceNotFound ? localizer["ConfirmBulkFixDetail_Generic"] : detail),
            yesText: localizer["ConfirmBulkFixConfirm"],
            cancelText: shared["Cancel"]) is true;
    }
}
