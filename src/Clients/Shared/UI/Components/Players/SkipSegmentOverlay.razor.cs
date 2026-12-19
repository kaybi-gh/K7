using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Server.Domain.Enums;
using K7.Shared;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Players;

public partial class SkipSegmentOverlay : IDisposable
{
    [Inject] private IPlayerService PlayerService { get; set; } = default!;
    [Inject] private IMediaService MediaService { get; set; } = default!;
    [Inject] private IUserPreferencesService UserPreferencesService { get; set; } = default!;
    [Inject] private PlaybackProgressTracker PlaybackProgressTracker { get; set; } = default!;
    [Inject] private IFeatureAccessService FeatureAccess { get; set; } = default!;
    [Inject] private IK7ServerService ApiClient { get; set; } = default!;
    [Inject] private InactivityPromptTracker InactivityTracker { get; set; } = default!;

    [Parameter] public Guid? MediaId { get; set; }
    [Parameter] public bool ControlsVisible { get; set; }

    public bool CanSkip => _visible && _activeSegment is not null;

    private readonly NextEpisodeCreditsOffer _creditsOffer = new();
    private string? _nextStillUrl;
    private bool? _watchCreditsSelected;
    private IReadOnlyList<MediaSegmentDto>? _segments;
    private MediaSegmentDto? _activeSegment;
    private VideoPlayerSettingsDto? _settings;
    private SkipSegmentPresenter.State _skipState;
    private double _acceptedSkipTime;
    private bool _visible;
    private bool _showSkippedNotification;
    private K7.Shared.Enums.MediaSegmentType _skippedSegmentType;
    private CancellationTokenSource? _notificationCts;
    private Guid? _loadedMediaId;
    private int _loadGeneration;

    protected override async Task OnParametersSetAsync()
    {
        await LoadSegmentsAsync(PlayerService.Source?.MediaId ?? MediaId);
    }

    protected override void OnInitialized()
    {
        PlayerService.CurrentTimeChanged += OnTimeChanged;
        PlayerService.PlayerUxSettingsChanged += OnPlayerUxSettingsChanged;
        PlayerService.SourceChanged += OnSourceChanged;
        PlayerService.PlaybackStateChanged += OnPlaybackStateChanged;
    }

    private void OnPlayerUxSettingsChanged()
    {
        if (PlayerService.VideoPlayerUxSettings is { } settings)
            _settings = settings;
    }

    protected override void OnParametersSet()
    {
        ApplyCurrentTime(render: false);
    }

    private void OnSourceChanged(PlayerSource source) =>
        _ = InvokeAsync(() => LoadSegmentsAsync(source.MediaId));

    private async Task LoadSegmentsAsync(Guid? mediaId)
    {
        if (mediaId is null)
        {
            _loadGeneration++;
            _loadedMediaId = null;
            _segments = null;
            ResetSkipSession();
            await InvokeAsync(StateHasChanged);
            return;
        }

        if (mediaId == _loadedMediaId)
            return;

        _loadGeneration++;
        var generation = _loadGeneration;
        _loadedMediaId = mediaId;
        _segments = null;
        ArmMediaChangeHold();
        await InvokeAsync(StateHasChanged);

        try
        {
            var segments = await MediaService.GetMediaSegmentsAsync(mediaId.Value);
            var settings = _settings ?? await UserPreferencesService.GetEffectiveVideoPlayerSettingsAsync();
            if (generation != _loadGeneration)
                return;

            _segments = segments;
            _settings = settings;
        }
        catch
        {
            if (generation != _loadGeneration)
                return;

            _segments = null;
        }

        ApplyCurrentTime(render: true);
    }

    private void ResetSkipSession()
    {
        ResetCreditsOffer();
        _skipState = default;
        _activeSegment = null;
        _visible = false;
        _showSkippedNotification = false;
    }

    /// <summary>
    /// Hide skip until the playhead leaves the previous item. Keeps
    /// <see cref="_acceptedSkipTime"/> so a transient empty source cannot forget it.
    /// </summary>
    private void ArmMediaChangeHold()
    {
        if (!_skipState.ClockHeld)
            _skipState = SkipSegmentPresenter.HoldForMediaChange(_acceptedSkipTime);

        _activeSegment = null;
        _visible = false;
        ResetCreditsOffer();
    }

    private void ResetCreditsOffer()
    {
        _creditsOffer.Reset();
        _nextStillUrl = null;
    }

    private void OnTimeChanged(double currentTimeSeconds) => ApplyTime(currentTimeSeconds, render: true);

    private void ApplyCurrentTime(bool render) => ApplyTime(PlayerService.CurrentTime, render);

    private void ApplyTime(double currentTimeSeconds, bool render)
    {
        // Parameter MediaId can still be the previous episode while Source is the
        // transient empty source. Only the player source identifies the clock.
        var mediaId = PlayerService.Source?.MediaId;
        // PlayIndexedFileAsync publishes an empty source and a synthetic 0 first.
        // Accepting that sample would forget the previous outro position.
        if (mediaId is null)
        {
            if (_visible || _activeSegment is not null)
            {
                _activeSegment = null;
                _visible = false;
                if (render)
                    _ = InvokeAsync(StateHasChanged);
            }

            return;
        }

        if (_loadedMediaId is not null && mediaId != _loadedMediaId)
        {
            ArmMediaChangeHold();
            _segments = null;
            _loadedMediaId = null;
            if (render)
                _ = InvokeAsync(StateHasChanged);
            return;
        }

        if (_segments is null && !_skipState.ClockHeld)
        {
            if (_visible || _activeSegment is not null)
            {
                ResetSkipSession();
                if (render)
                    _ = InvokeAsync(StateHasChanged);
            }

            return;
        }

        var result = SkipSegmentPresenter.Tick(
            _skipState,
            _segments,
            _settings,
            currentTimeSeconds,
            ControlsVisible,
            DateTime.UtcNow,
            _settings is null ? null : _creditsOffer.GetOutroBehavior(_settings));

        var visibleChanged = _visible != result.State.Visible || _activeSegment != result.State.ActiveSegment;
        _skipState = result.State;
        _activeSegment = result.State.ActiveSegment;
        _visible = result.State.Visible;
        if (!result.State.ClockHeld)
            _acceptedSkipTime = currentTimeSeconds;

        if (result.Action == SkipSegmentPresenter.ActionKind.AutoSkip
            && result.State.ActiveSegment is { } segment)
        {
            ApplySkip(segment);
        }

        var offerAction = ApplyCreditsOffer(currentTimeSeconds);

        if (render && (visibleChanged
            || result.Action != SkipSegmentPresenter.ActionKind.None
            || offerAction != NextEpisodeCreditsOffer.ActionKind.None))
            _ = InvokeAsync(StateHasChanged);
    }

    private NextEpisodeCreditsOffer.ActionKind ApplyCreditsOffer(double currentTimeSeconds)
    {
        var trustedClock = !_skipState.ClockHeld;
        if (trustedClock
            && PlaybackProgressTracker is { CurrentSerieId: { } serieId, CurrentMediaId: { } episodeId }
            && episodeId == _loadedMediaId
            && _creditsOffer.TryBeginLookup(_settings, _segments, currentTimeSeconds))
        {
            LoadNextEpisodeAsync(serieId, episodeId, _loadGeneration).FireAndForget();
        }

        var action = _creditsOffer.Update(
            _settings,
            trustedClock ? _activeSegment : null,
            currentTimeSeconds,
            PlayerService.Duration,
            ControlsVisible,
            () => _loadedMediaId is { } mediaId
                && InactivityTracker.ShouldPrompt(_settings?.InactivityPromptAfterEpisodes ?? 0, mediaId),
            DateTime.UtcNow);
        if (!_creditsOffer.IsVisible)
            _watchCreditsSelected = null;

        if (action == NextEpisodeCreditsOffer.ActionKind.PlayNext)
            InvokeAsync(() => PlayNextEpisodeAsync(automatic: true)).FireAndForget();

        return action;
    }

    private async Task LoadNextEpisodeAsync(Guid serieId, Guid episodeId, int generation)
    {
        LiteSerieEpisodeDto? nextEpisode = null;
        try
        {
            nextEpisode = await MediaService.GetNextEpisodeAsync(serieId, episodeId);
        }
        catch
        {
            // Without the card, the end of the episode offers the next one again.
        }

        if (generation != _loadGeneration)
            return;

        _nextStillUrl = ApiClient.GetAbsoluteUri(
            nextEpisode?.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Still)?
                .GetUri(MetadataPictureDisplayHelper.SizeFor(ImageDisplayRole.Card))?.OriginalString)?.AbsoluteUri;
        _creditsOffer.CompleteLookup(nextEpisode);
    }

    /// <summary>The full-screen offer takes over at the end.</summary>
    private void OnPlaybackStateChanged(PlaybackState state)
    {
        if (state == PlaybackState.Ended && _creditsOffer.Close())
            _ = InvokeAsync(StateHasChanged);
    }

    /// <summary>Select key while the controls are hidden. Returns false when nothing is offered.</summary>
    public bool TryActivateOffer()
    {
        if (_creditsOffer.IsVisible)
        {
            if (_watchCreditsSelected == true)
            {
                CloseCreditsOffer();
                return true;
            }

            InvokeAsync(() => PlayNextEpisodeAsync(automatic: false)).FireAndForget();
            return true;
        }

        if (!CanSkip)
            return false;

        SkipSegment();
        return true;
    }

    /// <summary>
    /// Left / Right while the controls are hidden: chooses a button of the next-episode card
    /// instead of moving in the video. Returns false when the card is not shown.
    /// </summary>
    public bool TrySelectCreditsButton(bool watchCredits)
    {
        if (!_creditsOffer.IsVisible || ControlsVisible)
            return false;

        _watchCreditsSelected = watchCredits;
        // The viewer is choosing: do not start the episode under their fingers.
        _creditsOffer.StopCountdown();
        _ = InvokeAsync(StateHasChanged);
        return true;
    }

    /// <summary>Closes the next-episode card and lets the credits play. False when it is not shown.</summary>
    public bool TryCloseCreditsOffer()
    {
        if (!_creditsOffer.IsVisible)
            return false;

        CloseCreditsOffer();
        return true;
    }

    private void CloseCreditsOffer()
    {
        InactivityTracker.RegisterUserActivity();
        _creditsOffer.Close();
        // The skip button comes back at once, without waiting for the next clock update.
        ApplyCurrentTime(render: false);
        _ = InvokeAsync(StateHasChanged);
    }

    private async Task PlayNextEpisodeAsync(bool automatic)
    {
        if (_creditsOffer.NextEpisode is not { } nextEpisode)
            return;

        // Already closed when the countdown ran out. A second press must not start it twice.
        if (!_creditsOffer.Leave() && !automatic)
            return;

        if (automatic)
            InactivityTracker.RegisterAutoAdvance(nextEpisode.Id);
        else
            InactivityTracker.RegisterUserActivity();

        StateHasChanged();

        var serieId = PlaybackProgressTracker.CurrentSerieId;
        var stillUrl = _nextStillUrl;
        NextEpisodeLauncher.LeaveDuringCredits(PlayerService, PlaybackProgressTracker);
        await NextEpisodeLauncher.PlayAsync(
            nextEpisode.Id,
            serieId,
            stillUrl,
            PlayerService,
            PlaybackProgressTracker,
            MediaService,
            FeatureAccess);
    }

    public void SkipSegment()
    {
        if (_skipState.ClockHeld || _skipState.ActiveSegment is null)
            return;

        var mediaId = PlayerService.Source?.MediaId;
        if (mediaId is null || mediaId != _loadedMediaId || _segments is null)
            return;

        if (SkipSegmentPresenter.FindActive(_segments, PlayerService.CurrentTime) != _skipState.ActiveSegment)
            return;

        ApplySkip(_skipState.ActiveSegment);
    }

    private void ApplySkip(MediaSegmentDto segment)
    {
        _skipState = _skipState with
        {
            Visible = false,
            Dismissed = true,
            LastSkipUtc = DateTime.UtcNow
        };
        _activeSegment = segment;
        _visible = false;

        if (SkipSegmentPresenter.CompletesPlayback(segment, PlayerService.Duration))
        {
            // The next-episode offer or the closed player already shows that the outro is over.
            SkipSegmentPresenter.EndPlaybackAfterOutroSkip(PlayerService);
            return;
        }

        PlayerService.Seek(segment.EndMs / 1000.0);
        ShowSkippedNotification(segment.Type);
    }

    public void Dispose()
    {
        _notificationCts?.Cancel();
        _notificationCts?.Dispose();
        PlayerService.CurrentTimeChanged -= OnTimeChanged;
        PlayerService.PlayerUxSettingsChanged -= OnPlayerUxSettingsChanged;
        PlayerService.SourceChanged -= OnSourceChanged;
        PlayerService.PlaybackStateChanged -= OnPlaybackStateChanged;
    }

    private void ShowSkippedNotification(K7.Shared.Enums.MediaSegmentType type)
    {
        _notificationCts?.Cancel();
        _notificationCts?.Dispose();
        _notificationCts = new CancellationTokenSource();

        _skippedSegmentType = type;
        _showSkippedNotification = true;

        var ct = _notificationCts.Token;
        _ = HideNotificationAfterDelayAsync(ct);
    }

    private async Task HideNotificationAfterDelayAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(SkipSegmentPresenter.SkippedNotificationDuration, ct);
            _showSkippedNotification = false;
            await InvokeAsync(StateHasChanged);
        }
        catch (TaskCanceledException)
        {
        }
    }
}
