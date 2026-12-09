using K7.Clients.Shared.Services.Diagnostics;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Entities.Metadatas.Files;
using K7.Shared.Dtos.Entities.Metadatas.Files.Tracks;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Dialogs;

/// <summary>
/// Reports a problem on a media of the catalog. The choices come from
/// <see cref="MediaIssueCatalog"/>, so the dialog offers what the server accepts. Unless the
/// reporter unchecks it, the playback report of the device is sent first and linked; a report
/// that fails to send does not hold back the problem. Closes with the saved
/// <see cref="MediaIssueDto"/>.
/// </summary>
public partial class ReportMediaIssueDialog
{
    /// <summary>Value of the track picker for "none / I do not know".</summary>
    public const int UnknownTrack = -1;

    private static readonly IReadOnlyList<string> _reportItems = ["report"];

    private IReadOnlyList<ButtonGroupOption<string>> _categoryOptions = [];
    private IReadOnlyList<ButtonGroupOption<string>> _problemOptions = [];
    private IReadOnlyList<TrackOption> _audioTracks = [];
    private IReadOnlyList<TrackOption> _subtitleTracks = [];
    private string? _category;
    private string? _problem;
    private int _trackIndex = UnknownTrack;
    private string? _comment = "";
    private bool _sendReport = true;
    private bool _sending;
    private string? _error;

    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = null!;

    [Inject] private IDiscoveryService Discovery { get; set; } = default!;
    [Inject] private IMediaService MediaService { get; set; } = default!;
    [Inject] private IClientDiagnosticReportBuilder ReportBuilder { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    [Parameter, EditorRequired] public Guid MediaId { get; set; }

    [Parameter, EditorRequired] public MediaType MediaType { get; set; }

    private MediaIssueLabels Labels => new(LabelsLocalizer);

    private bool PicksTrack => MediaIssueCatalog.PicksTrack(MediaType, _category);

    private bool CommentRequired => MediaIssueCatalog.RequiresComment(_problem);

    private IReadOnlyList<TrackOption> CurrentTracks =>
        _category == MediaIssueCatalog.Categories.Subtitles ? _subtitleTracks : _audioTracks;

    private bool CanSubmit =>
        !_sending
        && MediaIssueCatalog.IsAllowed(MediaType, _category, _problem)
        && (!CommentRequired || !string.IsNullOrWhiteSpace(_comment));

    protected override void OnParametersSet()
    {
        _categoryOptions =
        [
            .. MediaIssueCatalog.CategoriesFor(MediaType)
                .Select(category => new ButtonGroupOption<string>(category, Labels.Category(category), CategoryIcon(category)))
        ];
    }

    protected override async Task OnInitializedAsync()
    {
        // Only a movie or an episode has several tracks to choose from.
        if (MediaType is not (MediaType.Movie or MediaType.SerieEpisode))
            return;

        try
        {
            var media = await MediaService.GetMediaAsync(MediaId);
            var video = media?.IndexedFiles?
                .Select(file => file.FileMetadata)
                .OfType<VideoFileMetadataDto>()
                .FirstOrDefault();
            if (video is null)
                return;

            _audioTracks =
            [
                .. video.AudioTracks.Select(track => new TrackOption(
                    track.Index,
                    AudioTrackDisplayHelper.FormatLabel(track),
                    Flag(LanguageNormalizer.ResolveTrackLanguage(track.Language, track.Name))))
            ];
            _subtitleTracks =
            [
                .. video.SubtitleTracks.Select(track => new TrackOption(track.Index, SubtitleLabel(track), Flag(track.Language)))
            ];
        }
        catch (Exception)
        {
            // Without the tracks the reporter can still say "I do not know".
        }
    }

    private void OnCategoryChanged(string category)
    {
        _category = category;
        _problem = null;
        _trackIndex = UnknownTrack;
        _error = null;
        _problemOptions =
        [
            .. MediaIssueCatalog.ProblemsFor(MediaType, category)
                .Select(problem => new ButtonGroupOption<string>(problem, Labels.Problem(problem)))
        ];
    }

    private void OnProblemChanged(string problem)
    {
        _problem = problem;
        _error = null;
    }

    private void Cancel() => Dialog.Cancel();

    private async Task SubmitAsync()
    {
        if (!CanSubmit || _category is null || _problem is null)
            return;

        _sending = true;
        _error = null;
        try
        {
            var reportId = _sendReport ? await TryStoreReportAsync() : null;
            var track = PicksTrack && _trackIndex != UnknownTrack
                ? CurrentTracks.FirstOrDefault(t => t.Index == _trackIndex)
                : null;
            var comment = _comment?.Trim();
            var result = await Discovery.CreateMediaIssueAsync(new CreateMediaIssueRequest
            {
                MediaId = MediaId,
                Category = _category,
                Problem = _problem,
                TrackIndex = track?.Index,
                TrackLabel = track?.Label,
                Comment = string.IsNullOrEmpty(comment) ? null : comment,
                ClientReportId = reportId
            });

            if (result.Succeeded)
            {
                Snackbar.Add(L["Sent"], K7Severity.Success);
                Dialog.Close(K7DialogResult.Ok(result.Issue));
                return;
            }

            _error = result.ErrorCode == MediaIssueErrorCodes.AlreadyReported ? L["AlreadyReported"] : L["Refused"];
        }
        catch (Exception)
        {
            _error = L["SendFailed"];
        }
        finally
        {
            _sending = false;
        }
    }

    /// <summary>The id of the playback report, or null when it could not be sent: the problem goes anyway.</summary>
    private async Task<Guid?> TryStoreReportAsync()
    {
        try
        {
            var id = await ReportBuilder.StoreAsync();
            return id == Guid.Empty ? null : id;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string SubtitleLabel(SubtitleFileTrackDto track)
    {
        var type = track.IsHearingImpaired ? "SDH" : track.IsForced ? "Forced" : "Full";
        return AudioTrackDisplayHelper.FormatSubtitleLabel(track, type);
    }

    // The flag of the language of a track, as the playback options show it: it is what the eye looks for.
    private static string? Flag(string? language) =>
        SupportedLanguages.FindByCode(language ?? "")?.CountryCode;

    private static string CategoryIcon(string category) => category switch
    {
        MediaIssueCatalog.Categories.Video => Phosphor.MonitorPlay,
        MediaIssueCatalog.Categories.Audio => Phosphor.SpeakerHigh,
        MediaIssueCatalog.Categories.Subtitles => Phosphor.Subtitles,
        MediaIssueCatalog.Categories.Metadata => Phosphor.Info,
        _ => Phosphor.DotsThree
    };

    private sealed record TrackOption(int Index, string Label, string? CountryCode);
}
