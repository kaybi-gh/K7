using K7.Clients.Shared.Helpers;
using Microsoft.Maui.Controls.Shapes;

namespace K7.Clients.MAUI.Controls.Video;

/// <summary>
/// Card that offers the next episode over the credits while the video keeps playing.
/// <see cref="NextEpisodeCreditsOffer"/> decides when it shows and counts down, as for
/// <c>SkipSegmentOverlay.razor.cs</c>. The full-screen offer stays in the NextEpisode part.
/// </summary>
public sealed partial class NativeVideoPlayerOverlay
{
    private const double CreditsCardMargin = 24;
    private const double CreditsCardWidth = 380;

    private readonly NextEpisodeCreditsOffer _creditsOffer = new();
    private readonly Border _creditsCard = new();
    private readonly Image _creditsStill = new() { Aspect = Aspect.AspectFill };
    private readonly Label _creditsTitle = new();
    private readonly Label _creditsStatus = new();
    private readonly ProgressBar _creditsProgress = new();
    private readonly Button _creditsPlayButton = new();
    private readonly Button _creditsWatchButton = new();

    /// <summary>Button the select key presses while the controls are hidden.</summary>
    private bool _creditsWatchFocused;

    private bool IsCreditsCardVisible => _creditsCard.IsVisible;

    private void BuildCreditsCard()
    {
        var badge = new Label
        {
            Text = NativeStrings.NextEpisode,
            TextColor = NativeOverlayTheme.Accent,
            FontSize = 11,
            FontAttributes = FontAttributes.Bold
        };
        _creditsTitle.TextColor = Colors.White;
        _creditsTitle.FontSize = 14;
        _creditsTitle.LineBreakMode = LineBreakMode.TailTruncation;
        _creditsStatus.TextColor = Color.FromArgb("#B3FFFFFF");
        _creditsStatus.FontSize = 12;

        var stillFrame = new Border
        {
            WidthRequest = 112,
            HeightRequest = 63,
            Stroke = Colors.Transparent,
            BackgroundColor = Color.FromArgb("#14FFFFFF"),
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            Content = _creditsStill
        };
        var info = new VerticalStackLayout
        {
            Spacing = 2,
            VerticalOptions = LayoutOptions.Center,
            Children = { badge, _creditsTitle, _creditsStatus }
        };
        var episode = new Grid
        {
            ColumnSpacing = 12,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Star }
            }
        };
        Grid.SetColumn(info, 1);
        episode.Children.Add(stillFrame);
        episode.Children.Add(info);

        StyleCreditsButton(_creditsPlayButton, NativeStrings.PlayNow, NativeOverlayTheme.Accent, NativeOverlayTheme.OnAccent);
        _creditsPlayButton.Clicked += (_, _) => _ = PlayNextFromCreditsAsync(automatic: false);
        StyleCreditsButton(_creditsWatchButton, NativeStrings.WatchCredits, NativeOverlayTheme.OnMediaAction, Colors.White);
        _creditsWatchButton.Clicked += (_, _) => CloseCreditsOffer();

        var actions = new Grid
        {
            ColumnSpacing = 8,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star }
            }
        };
        Grid.SetColumn(_creditsWatchButton, 1);
        actions.Children.Add(_creditsPlayButton);
        actions.Children.Add(_creditsWatchButton);

        _creditsProgress.ProgressColor = NativeOverlayTheme.Accent;

        _creditsCard.Content = new VerticalStackLayout
        {
            Spacing = 10,
            Children = { episode, actions, _creditsProgress }
        };
        _creditsCard.WidthRequest = CreditsCardWidth;
        _creditsCard.Padding = new Thickness(12);
        _creditsCard.BackgroundColor = Color.FromArgb("#D1000000");
        _creditsCard.Stroke = Colors.Transparent;
        _creditsCard.StrokeShape = new RoundRectangle { CornerRadius = 12 };
        _creditsCard.HorizontalOptions = LayoutOptions.End;
        _creditsCard.VerticalOptions = LayoutOptions.End;
        _creditsCard.IsVisible = false;
        PlaceCreditsCard();
        Children.Add(_creditsCard);
    }

    private void StyleCreditsButton(Button button, string text, Color background, Color foreground)
    {
        button.Text = text;
        button.FontSize = 14;
        button.BackgroundColor = background;
        button.TextColor = foreground;
        button.Padding = new Thickness(10, 8);
        button.CornerRadius = 8;
        // Constant width: only the color changes with the focus, so the card does not move.
        button.BorderWidth = 2;
        button.BorderColor = Colors.Transparent;
        DisablePlatformFocus(button);
        NativeOverlayHover.ApplyHandCursor(button);
    }

    /// <summary>Bottom right corner, or above the controls while they are on screen.</summary>
    private void PlaceCreditsCard() =>
        _creditsCard.Margin = new Thickness(
            CreditsCardMargin,
            0,
            CreditsCardMargin,
            IsChromeVisible ? 116 : CreditsCardMargin);

    private void ResetCreditsOffer()
    {
        _creditsOffer.Reset();
        SyncCreditsCard();
    }

    /// <summary>Called on every clock update, after the skip state.</summary>
    private void UpdateCreditsOffer(double time)
    {
        var trustedClock = !_skipState.ClockHeld;
        var mediaId = _player.Source?.MediaId;
        if (trustedClock
            && mediaId is { } episodeId
            && _progressTracker is { CurrentSerieId: { } serieId } tracker
            && tracker.CurrentMediaId == episodeId
            && _creditsOffer.TryBeginLookup(_videoSettings, _segments, time))
        {
            _ = LoadCreditsNextEpisodeAsync(serieId, episodeId);
        }

        var action = _creditsOffer.Update(
            _videoSettings,
            trustedClock ? _skipState.ActiveSegment : null,
            time,
            _player.Duration,
            IsChromeVisible,
            () => mediaId is { } id
                && _inactivityTracker.ShouldPrompt(_videoSettings?.InactivityPromptAfterEpisodes ?? 0, id),
            DateTime.UtcNow);

        if (action == NextEpisodeCreditsOffer.ActionKind.None)
            return;

        SyncCreditsCard();
        if (action == NextEpisodeCreditsOffer.ActionKind.PlayNext)
            _ = PlayNextFromCreditsAsync(automatic: true);
    }

    private async Task LoadCreditsNextEpisodeAsync(Guid serieId, Guid episodeId)
    {
        K7.Shared.Dtos.Entities.Medias.LiteSerieEpisodeDto? next = null;
        try
        {
            if (_mediaService is not null)
                next = await _mediaService.GetNextEpisodeAsync(serieId, episodeId);
        }
        catch
        {
            // Without the card, the end of the episode offers the next one again.
        }

        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            if (_player.Source?.MediaId != episodeId)
                return;

            _creditsOffer.CompleteLookup(next);
            if (next is null)
                return;

            _creditsTitle.Text = FormatEpisodeLabel(next);
            var stillUrl = GetStillUrl(next.Pictures);
            _creditsStill.Source = string.IsNullOrEmpty(stillUrl) ? null : stillUrl;
        });
    }

    private void SyncCreditsCard()
    {
        var visible = _creditsOffer.IsVisible;
        var changed = _creditsCard.IsVisible != visible;
        _creditsCard.IsVisible = visible;

        if (visible)
        {
            var seconds = _creditsOffer.SecondsLeft;
            _creditsProgress.IsVisible = seconds is not null;
            _creditsProgress.Progress = _creditsOffer.CountdownDurationSeconds > 0
                ? (double)(seconds ?? 0) / _creditsOffer.CountdownDurationSeconds
                : 0;
            _creditsStatus.IsVisible = seconds is not null || _creditsOffer.AsksStillWatching;
            _creditsStatus.Text = seconds is { } left
                ? NativeStrings.PlayingIn(left)
                : NativeStrings.StillWatching;
        }

        if (!changed)
            return;

        NativeVideoDebug.Log("CreditsOffer visible=" + visible);
        _creditsWatchFocused = false;
        if (visible)
            PlaceCreditsCard();
        else if (IndexToTvFocusSlot(_tvChromeFocusIndex) is TvFocusSlot.CreditsPlay or TvFocusSlot.CreditsWatch)
            SetTvChromeFocusSlot(TvFocusSlot.Play);

        UpdateCreditsCardFocus();
        SyncTvSurfaceComposition();
    }

    /// <summary>
    /// Keys while the controls are hidden: select presses the highlighted button, Left / Right
    /// choose between the two instead of moving in the video.
    /// </summary>
    private bool TryHandleCreditsCardKey(bool left, bool right, bool select, bool isKeyUp)
    {
        if (!IsCreditsCardVisible)
            return false;

        if (select)
        {
            if (!isKeyUp)
                ActivateCreditsButton(_creditsWatchFocused);
            return true;
        }

        if (IsPhoneOrTablet() || (!left && !right))
            return false;

        if (!isKeyUp)
        {
            _creditsWatchFocused = right;
            // The viewer is choosing: do not start the episode under their fingers.
            _creditsOffer.StopCountdown();
            SyncCreditsCard();
            UpdateCreditsCardFocus();
        }

        return true;
    }

    private void ActivateCreditsButton(bool watchCredits)
    {
        if (watchCredits)
            CloseCreditsOffer();
        else
            _ = PlayNextFromCreditsAsync(automatic: false);
    }

    private void UpdateCreditsCardFocus()
    {
        var slot = IndexToTvFocusSlot(_tvChromeFocusIndex);
        var chrome = IsChromeVisible;
        var keys = !IsPhoneOrTablet();
        var watch = keys && (chrome ? slot == TvFocusSlot.CreditsWatch : _creditsWatchFocused);
        var play = keys && (chrome ? slot == TvFocusSlot.CreditsPlay : !_creditsWatchFocused);
        _creditsPlayButton.BorderColor = play ? Colors.White : Colors.Transparent;
        _creditsWatchButton.BorderColor = watch ? Colors.White : NativeOverlayTheme.OnMediaActionBorder;
    }

    /// <summary>"Watch credits" or Back: the skip button takes over until the end of the outro.</summary>
    private void CloseCreditsOffer()
    {
        _inactivityTracker.RegisterUserActivity();
        _creditsOffer.Close();
        SyncCreditsCard();
        ApplySkipSegmentAtCurrentTime();
    }

    private async Task PlayNextFromCreditsAsync(bool automatic)
    {
        if (_advancingToNextEpisode || _creditsOffer.NextEpisode is not { } next)
            return;

        _creditsOffer.Leave();
        SyncCreditsCard();
        HideChrome(force: true);

        _nextEpisode = next;
        await PlayNextEpisodeAsync(automatic, duringCredits: true);
    }
}
