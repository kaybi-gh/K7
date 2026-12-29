using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Shared;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Pages.Admin.Dialogs;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Diagnostics;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Requests;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

/// <summary>
/// The choices only a person can make, one at a time: which of two entries to keep, which album
/// these files are. Each answer goes to the server and brings the next one.
/// </summary>
public partial class AdminDiagnosticsDecidePanel : IDisposable
{
    private const int MaxAlbums = 100;
    private const string PositionKey = "at";

    private readonly CancellationTokenSource _cts = new();
    private IReadOnlyList<DuplicateGroupDto> _groups = [];
    private List<DiagnosticItemDto> _albums = [];
    private DiagnosticIssue _issue = DiagnosticIssue.DuplicateExternalId;
    private Guid? _libraryId;
    private bool _isLoading = true;
    private bool _loadFailed;
    private bool _isSubmitting;
    private int _index;
    private int _totalCount;

    [Inject] private IDiagnosticsService DiagnosticsService { get; set; } = default!;
    [Inject] private IMediaService MediaService { get; set; } = default!;
    [Inject] private IK7ServerService ApiClient { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    private DuplicateGroupDto? CurrentGroup => _index < _groups.Count ? _groups[_index] : null;

    private DiagnosticItemDto? CurrentAlbum => _index < _albums.Count ? _albums[_index] : null;

    private bool HasCurrent => !_isLoading && !_loadFailed && (CurrentGroup is not null || CurrentAlbum is not null);

    private double Progress => _totalCount == 0 ? 0 : Math.Min(100d, 100d * _index / _totalCount);

    private string DetailsHref =>
        $"/admin/diagnostics/details?issue={_issue}" + (_libraryId is { } id ? $"&libraryId={id}" : "");

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }

    protected override async Task OnInitializedAsync()
    {
        _libraryId = Guid.TryParse(PageFilterUrlSync.GetQueryValue(Navigation, "libraryId"), out var id) ? id : null;
        if (Enum.TryParse<DiagnosticIssue>(PageFilterUrlSync.GetQueryValue(Navigation, "issue"), true, out var issue)
            && DiagnosticIssueText.IsDecided(issue))
        {
            _issue = issue;
        }

        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        _isLoading = true;
        _loadFailed = false;
        try
        {
            if (_issue == DiagnosticIssue.MusicIdentificationReview)
            {
                var page = await DiagnosticsService.GetDiagnosticItemsAsync(
                    _libraryId, issue: _issue, pageNumber: 1, pageSize: MaxAlbums, cancellationToken: _cts.Token);
                _albums = page?.Items?.Where(i => i.MusicIdentificationReview is not null).ToList() ?? [];
                _totalCount = page?.TotalCount ?? 0;
            }
            else
            {
                var result = await DiagnosticsService.GetDuplicateGroupsAsync(_libraryId, _cts.Token);
                _groups = result.Groups;
                _totalCount = result.TotalCount;
            }
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested)
        {
            return;
        }
        catch (Exception)
        {
            _loadFailed = true;
        }
        finally
        {
            _isLoading = false;
        }

        _index = FindIndex(PageFilterUrlSync.GetQueryValue(Navigation, PositionKey));
    }

    /// <summary>Where the choice of the address is now: the ones settled since are gone from the list.</summary>
    private int FindIndex(string? value)
    {
        if (!Guid.TryParse(value, out var id))
            return 0;

        var index = _issue == DiagnosticIssue.MusicIdentificationReview
            ? _albums.FindIndex(a => a.EntityId == id)
            : _groups.ToList().FindIndex(g => g.Entries.Any(e => e.Id == id));
        return Math.Max(0, index);
    }

    private void Next()
    {
        _index++;
        // Kept in the address: a sheet opened to compare comes back to the same choice.
        PageFilterUrlSync.SetQuery(Navigation, new Dictionary<string, string?>
        {
            [PositionKey] = (CurrentGroup?.Entries[0].Id ?? CurrentAlbum?.EntityId)?.ToString()
        });
    }

    private Task KeepAsync(DuplicateGroupDto group, DuplicateEntryDto entry) => SubmitAsync(
        () => DiagnosticsService.FixDiagnosticItemsAsync(
            [.. group.Entries.Select(e => e.Id)], DiagnosticFixAction.MergeDuplicateExternalIds, entry.Id),
        L["MergeQueued"]);

    private Task IgnoreAsync()
    {
        IReadOnlyList<Guid> ids = CurrentGroup is { } group
            ? [.. group.Entries.Select(e => e.Id)]
            : CurrentAlbum is { } album ? [album.EntityId] : [];
        return ids.Count == 0
            ? Task.CompletedTask
            : SubmitAsync(
                () => DiagnosticsService.IgnoreDiagnosticItemsAsync(
                    new IgnoreDiagnosticItemsRequest { Issue = _issue, EntityIds = ids, Ignored = true }),
                string.Format(L["IgnoredDone"], ids.Count));
    }

    private Task UseCandidateAsync(DiagnosticItemDto album, MusicIdentificationCandidateDto candidate) => SubmitAsync(
        () => MediaService.ReidentifyMediaAsync(
            album.EntityId,
            new ReidentifyMediaRequest
            {
                SelectedProvider = MusicIdentificationReviewDialog.CandidateProvider,
                SelectedExternalId = candidate.ExternalId
            }),
        L["MusicIdentificationCandidateApplied"]);

    private Task KeepLocalAsync(DiagnosticItemDto album) => SubmitAsync(
        () => MediaService.KeepLocalMusicAlbumIdentificationAsync(album.EntityId),
        L["MusicIdentificationKeptLocal"]);

    private async Task SubmitAsync(Func<Task> action, string message)
    {
        if (_isSubmitting)
            return;

        _isSubmitting = true;
        try
        {
            await action();
            Snackbar.Add(message, K7Severity.Success);
            Next();
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
        finally
        {
            _isSubmitting = false;
        }
    }

    private Task ReIdentifyAsync(DuplicateEntryDto entry) =>
        ReIdentifyAsync(entry.Id, entry.MediaType, entry.LibraryId, entry.Name, entry.Year, artist: null);

    private Task ReIdentifyAsync(DiagnosticItemDto album) => ReIdentifyAsync(
        album.EntityId,
        MediaType.MusicAlbum,
        album.LibraryId,
        album.Identification?.Title ?? album.EntityName,
        year: null,
        album.Identification?.ArtistName);

    private async Task ReIdentifyAsync(Guid id, MediaType? type, Guid? libraryId, string name, int? year, string? artist)
    {
        if (await DiagnosticReIdentify.OpenAsync(DialogService, L, id, type, libraryId, name, year, artist))
        {
            Snackbar.Add(L["ReIdentifyIndexedFileSent"], K7Severity.Success);
            Next();
        }
    }

    private string? GetPictureUrl(MetadataPictureDto? picture) =>
        ApiClient.GetAbsoluteUri(picture?.GetUri(MetadataPictureSize.Small)?.OriginalString)?.AbsoluteUri;

    private static string PictureClass(MediaType? type) => type switch
    {
        MediaType.MusicAlbum or MediaType.MusicTrack or MediaType.MusicArtist => "diagnostics-decide__picture--square",
        _ => ""
    };
}
