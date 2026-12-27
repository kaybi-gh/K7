using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.Models;
using K7.Server.Domain.Enums;
using K7.Shared.Navigation;
using K7.Clients.Shared.Services;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Components;

public partial class EpisodeListItem : IDisposable
{
    private const int LongPressDelayMs = 600;
    private const double LongPressMoveThresholdSquared = 100;

    [Inject] private IStringLocalizer<SharedResource> SharedStrings { get; set; } = default!;
    [Inject] private NavigationManager NavigationManager { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private ILogger<EpisodeListItem> Logger { get; set; } = default!;
    [Inject] private IMediaCardContextMenuService ContextMenuService { get; set; } = default!;
    [Inject] private IFeatureAccessService FeatureAccess { get; set; } = default!;

    [Parameter, EditorRequired]
    public required LiteSerieEpisodeDto Episode { get; set; }

    [Parameter]
    public string? StillUrl { get; set; }

    [Parameter]
    public string? Href { get; set; }

    [Parameter]
    public EventCallback<LiteSerieEpisodeDto> OnPlay { get; set; }

    /// <summary>
    /// Picking the line plays the episode instead of opening its page: for a TV, which has no
    /// page for one episode.
    /// </summary>
    [Parameter]
    public bool PlayOnActivate { get; set; }

    [Parameter]
    public EventCallback<LiteSerieEpisodeDto> OnWatchStateChanged { get; set; }

    /// <summary>The line shows the stars of the user: on it when rated, else on the line being pointed at.</summary>
    [Parameter]
    public bool Rateable { get; set; }

    private readonly Guid _menuOwnerId = Guid.NewGuid();
    private ElementReference _menuTriggerRef;
    private bool _menuOpen;
    private bool _canSetWatchState;
    private bool _canRate;
    private bool _canOrganize;
    private bool _capsLoaded;
    private bool _longPressTriggered;
    private bool _preventNextClick;
    private bool _keyHeldDown;
    private bool _menuOpenedViaKeyboard;
    private CancellationTokenSource? _longPressCts;
    private double _touchStartX;
    private double _touchStartY;
    private int? _rating;
    private int? _lastRating;
    private Guid? _lastEpisodeId;

    private string? DurationLabel => EpisodeDisplayHelper.FormatDuration(Episode);

    private string? AirDateLabel => EpisodeDisplayHelper.FormatAirDate(Episode);

    private bool IsUnavailable =>
        !Episode.IndexedFileId.HasValue && !Episode.RemoteIndexedFileId.HasValue;

    private bool ShouldPreventLinkActivation =>
        _preventNextClick || _keyHeldDown || _longPressTriggered || _menuOpen;

    protected override void OnInitialized() =>
        ContextMenuService.Changed += OnContextMenuServiceChanged;

    protected override void OnParametersSet()
    {
        if (Episode.Id == _lastEpisodeId && Episode.UserRating == _lastRating)
            return;

        _lastEpisodeId = Episode.Id;
        _lastRating = Episode.UserRating;
        _rating = Episode.UserRating;
    }

    private void OnRatingChanged(int? rating) => _rating = rating;

    private void OnContextMenuServiceChanged()
    {
        var open = ContextMenuService.Current?.OwnerId == _menuOwnerId;
        if (open == _menuOpen)
            return;

        _menuOpen = open;
        if (!open)
        {
            _longPressTriggered = false;
            _preventNextClick = false;
            _menuOpenedViaKeyboard = false;
            _keyHeldDown = false;
            CancelLongPress();
        }

        InvokeAsync(StateHasChanged);
    }

    private Task PlayAsync()
    {
        if (IsUnavailable)
        {
            Snackbar.Add(SharedStrings["MediaUnavailableDetail"], K7Severity.Info);
            return Task.CompletedTask;
        }

        return OnPlay.HasDelegate
            ? OnPlay.InvokeAsync(Episode)
            : Task.CompletedTask;
    }

    private async Task OpenSharedMenuAsync()
    {
        _longPressTriggered = true;
        _preventNextClick = true;
        CancelLongPress();

        if (_menuOpenedViaKeyboard)
        {
            _menuOpenedViaKeyboard = false;
            try
            {
                await JS.InvokeVoidAsync("K7.suppressEnterUntilKeyUp");
            }
            catch (Exception ex) when (ex is JSDisconnectedException or InvalidOperationException or JSException)
            {
            }
        }

        if (!_capsLoaded)
        {
            var caps = await MediaCardMenuCapabilities.GetAsync(FeatureAccess);
            _canSetWatchState = caps.CanSetWatchState;
            _canRate = caps.CanRate;
            _canOrganize = caps.CanCreateLibrary;
            _capsLoaded = true;
        }

        ContextMenuService.Open(new MediaCardContextMenuRequest
        {
            OwnerId = _menuOwnerId,
            Anchor = _menuTriggerRef,
            AnchorKind = MediaCardContextMenuAnchorKind.Activator,
            Model = BuildMenuModel(),
            // A TV has no page for one episode.
            Href = PlayOnActivate ? null : Href,
            ShowPlay = !IsUnavailable,
            ShowRating = _canRate,
            ShowReview = _canRate,
            ShowOrganize = _canOrganize,
            ShowWatchState = _canSetWatchState,
            OnWatchStateChanged = EventCallback.Factory.Create(this, () => OnWatchStateChanged.InvokeAsync(Episode))
        });
    }

    private MediaCardViewModel BuildMenuModel() => new()
    {
        Id = Episode.Id.ToString(),
        Kind = MediaCardKind.Episode,
        MediaType = MediaType.SerieEpisode,
        Title = Episode.Title ?? SharedStrings["Untitled"],
        AdditionalInformations = $"S{Episode.SeasonNumber:D2}E{Episode.EpisodeNumber:D2}",
        PictureUrl = StillUrl,
        UserRating = _rating,
        Progress = Episode.UserState?.ProgressPercentage ?? 0,
        Watched = Episode.UserState?.IsCompleted == true,
        // The line is on the page of its season.
        RelatedLinks = MediaCardRelatedLinks.Build(Episode.SerieId, serieTitle: Episode.SerieTitle)
    };

    private void OnLinkFocusIn(FocusEventArgs e) => SyncEpisodeAnchorInUrl();

    private void SyncEpisodeAnchorInUrl() =>
        SyncEpisodeAnchorInUrlAsync().FireAndForget(Logger);

    private async Task SyncEpisodeAnchorInUrlAsync()
    {
        try
        {
            await JS.InvokeVoidAsync("K7.replaceUrlHash", $"ep-{Episode.EpisodeNumber}");
        }
        catch (Exception ex) when (ex is JSDisconnectedException or InvalidOperationException or JSException)
        {
        }
    }

    private void OnContextMenu(MouseEventArgs e)
    {
        _longPressTriggered = true;
        _preventNextClick = true;
        OpenSharedMenuAsync().FireAndForget(Logger);
    }

    private static bool IsEnterKey(KeyboardEventArgs e)
    {
        if (e.Key is "Enter" or "NumpadEnter" or "Select" or "DpadCenter")
            return true;

        // Code is a physical-key hint and can disagree with Key (WebKitGTK under WSLg reports
        // ArrowDown as NumpadEnter). Trust it only when Key did not identify the key.
        if (!string.IsNullOrEmpty(e.Key) && e.Key != "Unidentified")
            return false;

        return e.Code is "Enter" or "NumpadEnter" or "Select" or "DpadCenter";
    }

    private void OnKeyDown(KeyboardEventArgs e)
    {
        if (!IsEnterKey(e))
            return;

        if (e.Repeat && _longPressCts is not null)
            return;

        _keyHeldDown = true;
        CancelLongPress();
        _longPressTriggered = false;
        _longPressCts = new CancellationTokenSource();
        WaitForLongPressAsync(_longPressCts.Token, fromKeyboard: true).FireAndForget(Logger);
    }

    private async Task OnKeyUp(KeyboardEventArgs e)
    {
        if (!IsEnterKey(e))
            return;

        CancelLongPress();

        var wasShortPress = _keyHeldDown && !_longPressTriggered;
        _keyHeldDown = false;

        if (_longPressTriggered)
        {
            _preventNextClick = true;
            return;
        }

        if (wasShortPress && !string.IsNullOrEmpty(Href))
        {
            await SyncEpisodeAnchorInUrlAsync();
            NavigationManager.NavigateTo(Href);
        }
    }

    private void OnTouchStart(TouchEventArgs e)
    {
        if (e.Touches.Length == 0)
            return;

        CancelLongPress();
        _longPressTriggered = false;
        _touchStartX = e.Touches[0].ClientX;
        _touchStartY = e.Touches[0].ClientY;
        _longPressCts = new CancellationTokenSource();
        WaitForLongPressAsync(_longPressCts.Token).FireAndForget(Logger);
    }

    private void OnTouchMove(TouchEventArgs e)
    {
        if (_longPressCts is null || e.Touches.Length == 0)
            return;

        var dx = e.Touches[0].ClientX - _touchStartX;
        var dy = e.Touches[0].ClientY - _touchStartY;
        if (dx * dx + dy * dy > LongPressMoveThresholdSquared)
            CancelLongPress();
    }

    private void OnTouchEnd(TouchEventArgs e)
    {
        if (_longPressTriggered)
            _preventNextClick = true;

        CancelLongPress();
    }

    private void OnTouchCancel(TouchEventArgs e) => CancelLongPress();

    private async Task WaitForLongPressAsync(CancellationToken cancellationToken, bool fromKeyboard = false)
    {
        try
        {
            await Task.Delay(LongPressDelayMs, cancellationToken);
            await InvokeAsync(async () =>
            {
                if (cancellationToken.IsCancellationRequested)
                    return;

                _longPressTriggered = true;
                _preventNextClick = true;

                if (fromKeyboard)
                {
                    _menuOpenedViaKeyboard = true;
                    _keyHeldDown = false;
                }

                await OpenSharedMenuAsync();
            });
        }
        catch (TaskCanceledException)
        {
        }
    }

    private void CancelLongPress()
    {
        _longPressCts?.Cancel();
        _longPressCts?.Dispose();
        _longPressCts = null;
    }

    private void OnLinkClick(MouseEventArgs e)
    {
        if (ShouldPreventLinkActivation)
        {
            _preventNextClick = true;
            return;
        }

        if (PlayOnActivate)
            OnPlay.InvokeAsync(Episode).FireAndForget();
    }

    public void Dispose()
    {
        ContextMenuService.Changed -= OnContextMenuServiceChanged;
        if (_menuOpen)
            ContextMenuService.Close();
        CancelLongPress();
    }
}
