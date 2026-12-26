using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Dtos;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Components.Players;

/// <summary>
/// Queue of the full screen music player: what comes next, what played, and the similar and
/// suggested tracks. The player renders it again on every change of the queue.
/// </summary>
public partial class MusicPlayerQueue
{
    private List<AudioQueueItem> _similarTracks = [];
    private List<AudioQueueItem> _suggestionTracks = [];
    private bool _similarLoading;
    private bool _suggestionsLoading;
    private Guid? _similarLoadedForTrackId;
    private Guid? _suggestionsLoadedForTrackId;
    private List<int> _upcomingIndexes = [];
    private (int Index, int Count) _upcomingFor = (-1, -1);

    [Inject] private IStringLocalizer<SharedResource> S { get; set; } = default!;
    [Inject] private IAudioPlayerService Audio { get; set; } = default!;
    [Inject] private IMediaService Server { get; set; } = default!;
    [Inject] private IMusicIntelligenceClientService MusicIntelligence { get; set; } = default!;
    [Inject] private IK7ServerService ApiClient { get; set; } = default!;

    [Parameter] public QueueTab Tab { get; set; }
    [Parameter] public EventCallback<QueueTab> TabChanged { get; set; }
    [Parameter] public bool MusicIntelligenceAvailable { get; set; }

    /// <summary>
    /// The queue page of phones: lighter rows, without the current track, which the bar above
    /// the list shows.
    /// </summary>
    [Parameter] public bool Compact { get; set; }

    private IReadOnlyList<TabOption<QueueTab>> TabOptions => MusicIntelligenceAvailable
        ? [new(QueueTab.UpNext, S["UpNext"]), new(QueueTab.Previous, S["Previous"]), new(QueueTab.Similar, S["Similar"]), new(QueueTab.Suggestions, S["Suggestions"])]
        : [new(QueueTab.UpNext, S["UpNext"]), new(QueueTab.Previous, S["Previous"])];

    private List<int> UpcomingIndexes
    {
        get
        {
            var key = (Audio.CurrentIndex, Audio.Queue.Count);
            if (_upcomingFor != key)
            {
                _upcomingFor = key;
                var first = key.CurrentIndex + 1;
                _upcomingIndexes = [.. Enumerable.Range(first, Math.Max(0, key.Count - first))];
            }

            return _upcomingIndexes;
        }
    }

    private static string FormatTime(double seconds) => FullScreenMusicPlayer.FormatTime(seconds);

    private async Task PlayFromQueue(int index)
    {
        if (index == Audio.CurrentIndex) return;
        await Audio.SkipToIndexAsync(index);
    }

    private async Task PlayFromHistory(int historyIndex)
    {
        if (historyIndex < 0 || historyIndex >= Audio.PlayHistory.Count) return;
        await Audio.PlayTrackAsync(Audio.PlayHistory[historyIndex]);
    }

    private async Task OnHistoryItemKeyDown(KeyboardEventArgs e, int historyIndex)
    {
        if (e.Key is "Enter" or " ")
            await PlayFromHistory(historyIndex);
    }

    private async Task OnQueueItemKeyDown(KeyboardEventArgs e, int index)
    {
        if (e.Code is "Enter" or "Space")
        {
            await PlayFromQueue(index);
        }
    }

    private async Task OnTabChangedAsync(QueueTab tab)
    {
        await TabChanged.InvokeAsync(tab);
        if (tab == QueueTab.Similar)
            await LoadSimilarTracksAsync();
        else if (tab == QueueTab.Suggestions)
            await LoadSuggestionTracksAsync();
    }

    private async Task LoadSimilarTracksAsync()
    {
        if (Audio.CurrentTrack is null) return;

        var currentId = Audio.CurrentTrack.MediaId;
        if (currentId == _similarLoadedForTrackId) return;

        _similarLoading = true;
        _similarTracks = [];
        StateHasChanged();

        try
        {
            var matches = await MusicIntelligence.GetSimilarTracksAsync(currentId);
            if (matches.Count == 0)
            {
                // Keep the spinner visible while AudioMuse finishes warming / indexing.
                await Task.Delay(1500);
                matches = await MusicIntelligence.GetSimilarTracksAsync(currentId);
            }

            _similarTracks = await HydrateMiTracksAsync(matches);

            if (_similarTracks.Count > 0)
                _similarLoadedForTrackId = currentId;
        }
        catch
        {
            _similarTracks = [];
        }

        _similarLoading = false;
    }

    private async Task LoadSuggestionTracksAsync()
    {
        if (Audio.CurrentTrack is null) return;

        var currentId = Audio.CurrentTrack.MediaId;
        if (currentId == _suggestionsLoadedForTrackId) return;

        _suggestionsLoading = true;
        _suggestionTracks = [];
        StateHasChanged();

        try
        {
            var recentIds = Audio.Queue
                .Take(Audio.CurrentIndex + 1)
                .Select(t => t.MediaId)
                .Distinct()
                .ToList();

            var matches = await MusicIntelligence.GetSuggestionsAsync(recentIds);
            if (matches.Count == 0)
            {
                await Task.Delay(1500);
                matches = await MusicIntelligence.GetSuggestionsAsync(recentIds);
            }

            _suggestionTracks = await HydrateMiTracksAsync(matches);

            if (_suggestionTracks.Count > 0)
                _suggestionsLoadedForTrackId = currentId;
        }
        catch
        {
            _suggestionTracks = [];
        }

        _suggestionsLoading = false;
    }

    private async Task<List<AudioQueueItem>> HydrateMiTracksAsync(IReadOnlyList<MusicIntelligenceTrackMatchDto> matches)
    {
        if (matches.Count == 0)
            return [];

        var trackIds = matches.Select(m => m.ItemId).ToList();
        var tracks = await IntelligentSearchHelper.LoadScopedTracksAsync(
            Server,
            trackIds,
            libraryIds: null,
            libraryGroupIds: null);

        var matchMap = matches
            .GroupBy(m => m.ItemId)
            .ToDictionary(g => g.Key, g => g.First());

        return MusicTrackQueueMapper.ToQueueItems(tracks, ApiClient, matchMap, S["Untitled"]);
    }

    private async Task PlaySuggestionFromIndex(int index)
    {
        if (index < 0 || index >= _suggestionTracks.Count) return;
        await Audio.PlayTracksAsync(_suggestionTracks, index);
        Audio.SetQueueTitle(S["Suggestions"]);
    }

    private async Task OnSuggestionItemKeyDown(KeyboardEventArgs e, int index)
    {
        if (e.Code is "Enter" or "Space")
            await PlaySuggestionFromIndex(index);
    }

    private async Task PlaySimilarFromIndex(int index)
    {
        if (index < 0 || index >= _similarTracks.Count) return;
        await Audio.PlayTracksAsync(_similarTracks, index);
        Audio.SetQueueTitle(S["Similar"]);
    }

    private async Task OnSimilarItemKeyDown(KeyboardEventArgs e, int index)
    {
        if (e.Code is "Enter" or "Space")
            await PlaySimilarFromIndex(index);
    }
}
