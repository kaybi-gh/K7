using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using K7.Shared.Theming;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Components;

public enum MediaCardVariant { Poster, Cover, Backdrop }

public partial class MediaCard : IDisposable
{
    [Parameter] public bool Skeleton { get; set; }
    [Parameter] public MediaCardViewModel Model { get; set; } = default!;
    [Parameter] public MediaCardVariant Variant { get; set; } = MediaCardVariant.Poster;
    [Parameter] public string? Href { get; set; }
    [Parameter] public bool OverlayEnabled { get; set; }
    [Parameter] public bool HoverOverlayEnabled { get; set; }
    [Parameter] public bool Selected { get; set; }
    [Parameter] public bool ContextMenuEnabled { get; set; } = true;
    [Parameter] public bool ProgressEnabled { get; set; }
    [Parameter] public bool WatchedStatusEnabled { get; set; }
    [Parameter] public bool FooterVisible { get; set; }
    [Parameter] public bool ExcludeMenuEnabled { get; set; }
    [Parameter] public bool ContinueWatchingMenuEnabled { get; set; }
    [Parameter] public bool WatchStateMenuEnabled { get; set; }
    [Parameter] public int? BulkEpisodeCount { get; set; }
    [Parameter] public bool IsAdmin { get; set; }
    [Parameter] public EventCallback OnExcludeForSelf { get; set; }
    [Parameter] public EventCallback OnExcludeForOthers { get; set; }
    [Parameter] public EventCallback OnDismissFromContinueWatching { get; set; }
    [Parameter] public EventCallback OnWatchStateChanged { get; set; }
    [Parameter] public EventCallback OnFocused { get; set; }
    /// <summary>When set, short-press / click invokes this instead of navigating to <see cref="Href"/>.</summary>
    [Parameter] public EventCallback OnActivated { get; set; }
    [Parameter] public string? ElementId { get; set; }
    [Parameter] public RenderFragment? CoverContent { get; set; }

    /// <summary>Items of the context menu, in place of the ones of a catalog media.</summary>
    [Parameter] public RenderFragment? ContextMenuContent { get; set; }
    [Parameter] public string? PlaceholderIcon { get; set; }
    /// <summary>Optional top-right type badge icon (e.g. sparkle for dynamic playlists).</summary>
    [Parameter] public string? TypeBadgeIcon { get; set; }
    /// <summary>Native img loading hint. Prefer lazy; TV browse preloads nearby pages separately.</summary>
    [Parameter] public string ImageLoading { get; set; } = "lazy";

    /// <summary>Card style preferences of the user, cascaded by the main layout. None means the defaults.</summary>
    [CascadingParameter] public MediaCardStyleContext? CardStyles { get; set; }

    [Inject] private NavigationManager NavigationManager { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private ILogger<MediaCard> Logger { get; set; } = default!;
    [Inject] private IMediaCardContextMenuService ContextMenuService { get; set; } = default!;
    [Inject] private IFeatureAccessService FeatureAccess { get; set; } = default!;
    [Inject] private IStringLocalizer<MediaCard> L { get; set; } = default!;

    private const int LongPressDelayMs = 600;
    private const double LongPressMoveThresholdSquared = 100;
    private const double DragCancelClickThresholdSquared = 100; // 10px

    private readonly Guid _menuOwnerId = Guid.NewGuid();
    private bool _parametersPending;
    private RenderState? _lastRenderState;
    private bool _menuOpen;
    private bool _longPressTriggered;
    private bool _keyHeldDown;
    private bool _menuOpenedViaKeyboard;
    private bool _preventNextClick;
    private bool _dragSuppressClick;
    private bool _watchStateMenuVisible;
    private bool _showRating;
    private bool _showReview;
    private bool _showPlaylist;
    private bool _showCollection;
    private string? _menuCapabilitiesKey;
    private CancellationTokenSource? _longPressCts;
    private double _touchStartX;
    private double _touchStartY;
    private double _pointerStartX;
    private double _pointerStartY;
    private ElementReference _longPressContainerRef;
    private DotNetObjectReference<MediaCard>? _longPressDotNetRef;
    private bool _longPressRegistered;

    // Role-scoped menu flags shared across remounted cards (Virtualize recycle).

    private string? DisplaySubtitle
    {
        get
        {
            if (Model is null)
                return null;

            if (!string.IsNullOrWhiteSpace(Model.AdditionalInformations))
                return Model.AdditionalInformations;

            if (Model.Kind == MediaCardKind.Season && Model.SeasonNumber is int season)
            {
                var template = L["SeasonNumber"].Value;
                return template.Contains("{0}", StringComparison.Ordinal)
                    ? string.Format(template, season)
                    : template;
            }

            return null;
        }
    }

    private MediaCardStyleDto CardStyle => MediaCardStyleContext.Resolve(CardStyles, Model);

    private string? ShownSubtitle => CardStyle.ShowSubtitle ? DisplaySubtitle : null;

    private string? DetailsLine => CardStyle.DetailsPlacement == CardDetailPlacement.Below
        ? MediaCardDetails.Build(Model, CardStyle.Details, ShownSubtitle, L)
        : null;

    private IReadOnlyList<string> DetailBadges => CardStyle.DetailsPlacement == CardDetailPlacement.Below
        ? []
        : MediaCardDetails.Parts(Model, CardStyle.Details, ShownSubtitle, L);

    // The "time left" label of a card in progress, shown on hover and focus.
    private bool ShowsProgressLabel => ProgressEnabled && Model is not null && !ProgressBarIsHidden();

    private string BadgesClass => CardStyle.DetailsPlacement == CardDetailPlacement.Hover
        ? "media-card-badges media-card-badges--hover"
        : "media-card-badges";

    // A skeleton has no item yet: it reserves the details line whenever the style has one.
    private bool SkeletonDetailsShown =>
        CardStyle.Details.Count > 0 && CardStyle.DetailsPlacement == CardDetailPlacement.Below;

    private bool SkeletonFooterShown =>
        FooterVisible && (CardStyle.ShowTitle || CardStyle.ShowSubtitle || SkeletonDetailsShown);

    // A footer with nothing in it would only leave a gap under the artwork.
    private bool FooterShown =>
        FooterVisible && (CardStyle.ShowTitle || CardStyle.ShowSubtitle || DetailsLine is not null);

    // A wide card shows the backdrop when the item has one, else its poster or cover, cropped.
    private string? CardPictureUrl =>
        Variant == MediaCardVariant.Backdrop && !string.IsNullOrEmpty(Model.LandscapeUrl)
            ? Model.LandscapeUrl
            : Model.PictureUrl;

    private string? TitleLinkHref =>
        !string.IsNullOrEmpty(Model?.TitleHref) ? Model.TitleHref : Href;

    private bool LongPressEnabled =>
        ContextMenuEnabled
        && (ContextMenuContent is not null || OverlayEnabled || ExcludeMenuEnabled || ContinueWatchingMenuEnabled || _watchStateMenuVisible || _showRating || _showReview || _showPlaylist || _showCollection);

    private string GetRootClass()
    {
        var classes = new List<string>();
        if (_menuOpen)
            classes.Add("media-card--menu-open");
        if (Selected)
            classes.Add("media-card--selected");
        if (CardStyle.Hover == CardHoverStyle.Zoom)
            classes.Add("media-card--hover-zoom");
        else if (CardStyle.Hover == CardHoverStyle.Lift)
            classes.Add("media-card--hover-lift");
        return string.Join(" ", classes);
    }

    private string VariantClass => Variant switch
    {
        MediaCardVariant.Cover => "media-card--cover",
        MediaCardVariant.Backdrop => "media-card--backdrop",
        _ => "media-card--poster"
    };

    private bool ProgressBarIsHidden() => Model.Progress < 1 || Model.Progress >= 100;

    private string GetOverlayProgressLabel()
    {
        if (Model.RuntimeMinutes is > 0)
        {
            var remainingMinutes = (int)Math.Ceiling(Model.RuntimeMinutes.Value * (1 - Model.Progress / 100d));
            if (remainingMinutes < 1)
                remainingMinutes = 1;

            var hours = remainingMinutes / 60;
            var minutes = remainingMinutes % 60;
            if (hours > 0)
                return L["RemainingHoursMinutes", hours, minutes];

            return L["RemainingMinutes", remainingMinutes];
        }

        return L["ProgressPercent", (int)Math.Round(Model.Progress)];
    }

    // Parents pass new EventCallback instances on every render, so Blazor re-diffed every card
    // (and its image) each time a Home row, a grid or a season page rendered. Parent-driven
    // renders now go through only when something the card displays changed. Internal state
    // changes (menu, long press, drag) do not go through SetParametersAsync and still render.
    public override Task SetParametersAsync(ParameterView parameters)
    {
        _parametersPending = true;
        return base.SetParametersAsync(parameters);
    }

    protected override bool ShouldRender()
    {
        if (!_parametersPending)
            return true;

        _parametersPending = false;

        // Arbitrary child content cannot be compared.
        if (CoverContent is not null)
            return true;

        var state = CaptureRenderState();
        if (state == _lastRenderState)
            return false;

        _lastRenderState = state;
        return true;
    }

    // Model is copied: feeds patch Progress / Watched on the same instance.
    private RenderState CaptureRenderState() => new(
        Model is null ? null : Model with { },
        Skeleton,
        Variant,
        Href,
        OverlayEnabled,
        HoverOverlayEnabled,
        Selected,
        ContextMenuEnabled,
        ProgressEnabled,
        WatchedStatusEnabled,
        FooterVisible,
        ExcludeMenuEnabled,
        ContinueWatchingMenuEnabled,
        WatchStateMenuEnabled,
        BulkEpisodeCount,
        IsAdmin,
        ElementId,
        PlaceholderIcon,
        TypeBadgeIcon,
        ImageLoading,
        CardStyles,
        // The items are drawn by the menu host when it opens: only their presence matters here.
        ContextMenuContent is not null,
        OnActivated.HasDelegate,
        OnFocused.HasDelegate,
        OnWatchStateChanged.HasDelegate,
        OnExcludeForSelf.HasDelegate,
        OnExcludeForOthers.HasDelegate,
        OnDismissFromContinueWatching.HasDelegate);

    private sealed record RenderState(
        MediaCardViewModel? Model,
        bool Skeleton,
        MediaCardVariant Variant,
        string? Href,
        bool OverlayEnabled,
        bool HoverOverlayEnabled,
        bool Selected,
        bool ContextMenuEnabled,
        bool ProgressEnabled,
        bool WatchedStatusEnabled,
        bool FooterVisible,
        bool ExcludeMenuEnabled,
        bool ContinueWatchingMenuEnabled,
        bool WatchStateMenuEnabled,
        int? BulkEpisodeCount,
        bool IsAdmin,
        string? ElementId,
        string? PlaceholderIcon,
        string? TypeBadgeIcon,
        string ImageLoading,
        MediaCardStyleContext? CardStyles,
        bool ContextMenuContent,
        bool HasActivated,
        bool HasFocused,
        bool HasWatchStateChanged,
        bool HasExcludeForSelf,
        bool HasExcludeForOthers,
        bool HasDismissFromContinueWatching);

    protected override void OnInitialized() =>
        ContextMenuService.Changed += OnContextMenuServiceChanged;

    protected override async Task OnParametersSetAsync()
    {
        if (Model is null)
        {
            _watchStateMenuVisible = false;
            _showRating = false;
            _showReview = false;
            _showPlaylist = false;
            _showCollection = false;
            _menuCapabilitiesKey = null;
            return;
        }

        var hasValidMediaId = Guid.TryParse(Model.Id, out _);
        // Key by kind/type/flags only - not media Id - so remounts reuse resolved flags.
        var capabilitiesKey = $"{Model.Kind}|{Model.MediaType}|{WatchStateMenuEnabled}|{hasValidMediaId}";
        if (_menuCapabilitiesKey == capabilitiesKey)
            return;

        _menuCapabilitiesKey = capabilitiesKey;

        var shared = await MediaCardMenuCapabilities.GetAsync(FeatureAccess);
        var mediaType = MediaCardMenuActions.InferMediaType(Model);

        _watchStateMenuVisible = hasValidMediaId
            && WatchStateMenuEnabled
            && WatchStateActions.SupportsWatchState(Model.Kind)
            && shared.CanSetWatchState;

        _showRating = hasValidMediaId && shared.CanRate;
        _showReview = hasValidMediaId && shared.CanRate && MediaCardMenuActions.SupportsReview(mediaType);
        _showPlaylist = hasValidMediaId && shared.CanCreateLibrary && MediaCardMenuActions.SupportsPlaylist(mediaType);
        _showCollection = hasValidMediaId && shared.CanCreateLibrary && MediaCardMenuActions.SupportsCollection(mediaType);
    }

    private async Task OnFocusInAsync()
    {
        await EnsureLongPressRegisteredAsync();
        await NotifyFocusedAsync();
    }

    private async Task EnsureLongPressRegisteredAsync()
    {
        if (_longPressRegistered || !LongPressEnabled)
            return;

        try
        {
            _longPressDotNetRef ??= DotNetObjectReference.Create(this);
            await JS.InvokeVoidAsync("K7.registerMediaCardLongPress", _longPressContainerRef, _longPressDotNetRef);
            _longPressRegistered = true;
        }
        catch (JSDisconnectedException)
        {
        }
        catch (InvalidOperationException)
        {
        }
        catch (JSException)
        {
        }
    }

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
            CancelLongPress();
        }

        InvokeAsync(StateHasChanged);
    }

    [JSInvokable]
    public async Task OpenContextMenuFromLongPressAsync()
    {
        if (!LongPressEnabled)
            return;

        _longPressTriggered = true;
        _preventNextClick = true;
        _menuOpenedViaKeyboard = true;
        _keyHeldDown = false;
        CancelLongPress();

        try
        {
            await JS.InvokeVoidAsync("K7.suppressEnterUntilKeyUp");
        }
        catch (JSDisconnectedException)
        {
        }
        catch (InvalidOperationException)
        {
        }
        catch (JSException)
        {
        }

        await OpenSharedMenuAsync();
    }

    [JSInvokable]
    public Task CloseContextMenuFromBackAsync()
    {
        if (!_menuOpen)
            return Task.CompletedTask;

        ContextMenuService.Close();
        return Task.CompletedTask;
    }

    private Task OpenSharedMenuAsync()
    {
        if (!LongPressEnabled || Model is null)
            return Task.CompletedTask;

        _longPressTriggered = true;
        _preventNextClick = true;
        CancelLongPress();

        if (_menuOpenedViaKeyboard)
        {
            _menuOpenedViaKeyboard = false;
            try
            {
                _ = JS.InvokeVoidAsync("K7.suppressEnterUntilKeyUp");
            }
            catch (Exception ex) when (ex is JSDisconnectedException or InvalidOperationException or JSException)
            {
            }
        }

        // Persist focus/scroll restore target even when activation goes through the menu.
        _ = NotifyFocusedAsync();

        ContextMenuService.Open(new MediaCardContextMenuRequest
        {
            OwnerId = _menuOwnerId,
            Model = Model,
            Anchor = _longPressContainerRef,
            AnchorKind = MediaCardContextMenuAnchorKind.Card,
            Href = Href,
            Title = Model.Title,
            Content = ContextMenuContent,
            ShowPlay = OverlayEnabled && !string.IsNullOrEmpty(Href),
            ShowRating = _showRating,
            ShowReview = _showReview,
            ShowPlaylist = _showPlaylist,
            ShowCollection = _showCollection,
            ShowWatchState = _watchStateMenuVisible,
            ExcludeMenuEnabled = ExcludeMenuEnabled,
            ContinueWatchingMenuEnabled = ContinueWatchingMenuEnabled,
            IsAdmin = IsAdmin,
            BulkEpisodeCount = BulkEpisodeCount,
            OnExcludeForSelf = OnExcludeForSelf,
            OnExcludeForOthers = OnExcludeForOthers,
            OnDismissFromContinueWatching = OnDismissFromContinueWatching,
            OnWatchStateChanged = OnWatchStateChanged
        });

        return Task.CompletedTask;
    }

    private void OnContextMenu(MouseEventArgs e)
    {
        if (!LongPressEnabled)
            return;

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

        // Always record keydown on this card. A keyup without a matching keydown
        // means Enter started on another control (e.g. My Space hub) before focus
        // moved here after navigation - do not treat that as activation.
        if (e.Repeat && _keyHeldDown)
            return;

        _keyHeldDown = true;

        if (!LongPressEnabled)
            return;

        if (e.Repeat && _longPressCts is not null)
            return;

        _ = EnsureLongPressRegisteredAsync();

        CancelLongPress();
        _longPressTriggered = false;
        _longPressCts = new CancellationTokenSource();
        WaitForLongPressAsync(_longPressCts.Token, fromKeyboard: true).FireAndForget(Logger);
    }

    private async Task OnKeyUp(KeyboardEventArgs e)
    {
        if (!IsEnterKey(e))
            return;

        if (!_keyHeldDown)
            return;

        if (LongPressEnabled)
        {
            CancelLongPress();

            var wasShortPress = !_longPressTriggered;
            _keyHeldDown = false;

            if (_longPressTriggered)
            {
                _preventNextClick = true;
                return;
            }

            if (!wasShortPress)
                return;
        }
        else
        {
            _keyHeldDown = false;
        }

        await ActivateAsync();
    }

    private void OnTouchStart(TouchEventArgs e)
    {
        if (!LongPressEnabled || e.Touches.Length == 0)
            return;

        _ = EnsureLongPressRegisteredAsync();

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
            _longPressTriggered = true;
            _preventNextClick = true;

            if (fromKeyboard)
            {
                _menuOpenedViaKeyboard = true;

                // The physical keyup that ends this long-press is swallowed by
                // navigation.js (K7._suppressEnterUntilKeyUp) and never reaches
                // OnKeyUp, so this flag must be cleared here or it stays stuck
                // "true". Otherwise a later, unrelated keyup that lands back on
                // this element (e.g. after closing the context menu restores
                // focus here) gets misread as the release of a genuine short
                // press and triggers navigation.
                _keyHeldDown = false;

                try
                {
                    await JS.InvokeVoidAsync("K7.suppressEnterUntilKeyUp");
                }
                catch (Exception ex) when (ex is JSDisconnectedException or InvalidOperationException or JSException)
                {
                }
            }

            await InvokeAsync(OpenSharedMenuAsync);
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

    private bool ShouldPreventLinkActivation =>
        OnActivated.HasDelegate
        || _preventNextClick
        || _keyHeldDown
        || _longPressTriggered
        || _menuOpen
        || _dragSuppressClick;

    private void OnLinkPointerDown(PointerEventArgs e)
    {
        if (e.Button != 0)
            return;

        _dragSuppressClick = false;
        _pointerStartX = e.ClientX;
        _pointerStartY = e.ClientY;
    }

    private void OnLinkPointerMove(PointerEventArgs e)
    {
        if (_dragSuppressClick)
            return;

        var dx = e.ClientX - _pointerStartX;
        var dy = e.ClientY - _pointerStartY;
        if (dx * dx + dy * dy <= DragCancelClickThresholdSquared)
            return;

        _dragSuppressClick = true;
        // Refresh @onclick:preventDefault before the click event is dispatched.
    }

    private async Task OnLinkClick(MouseEventArgs e)
    {
        var blocked = _preventNextClick || _keyHeldDown || _longPressTriggered || _menuOpen || _dragSuppressClick;
        _dragSuppressClick = false;

        if (blocked)
        {
            // Keep _preventNextClick for long-press / menu flows; drag only needed this click.
            if (_longPressTriggered || _menuOpen || _keyHeldDown)
                _preventNextClick = true;
            return;
        }

        RememberBackdrop();

        // Touch / mouse often activate without a prior focusin.
        // Notify parents before navigation/action so scroll/focus restore can save position.
        await NotifyFocusedAsync();

        if (OnActivated.HasDelegate)
            await OnActivated.InvokeAsync();
    }

    private Task OnActivateClick(MouseEventArgs e) => OnLinkClick(e);

    private async Task ActivateAsync()
    {
        RememberBackdrop();
        await NotifyFocusedAsync();

        if (OnActivated.HasDelegate)
        {
            await OnActivated.InvokeAsync();
            return;
        }

        if (!string.IsNullOrEmpty(Href))
            NavigationManager.NavigateTo(Href);
    }

    // Before anything awaits: the page of the media is built right after the click.
    private void RememberBackdrop()
    {
        if (Model is { MediaType: MediaType.Movie or MediaType.Serie, SoftHeroBackdrop: false })
            MediaBackdropMemory.Remember(Model.Id, Model.BackdropUrl);
    }

    private Task NotifyFocusedAsync() =>
        OnFocused.HasDelegate ? OnFocused.InvokeAsync() : Task.CompletedTask;

    public void Dispose()
    {
        ContextMenuService.Changed -= OnContextMenuServiceChanged;
        if (_menuOpen)
            ContextMenuService.Close();

        CancelLongPress();

        if (_longPressRegistered)
        {
            try
            {
                JS.InvokeVoidAsync("K7.unregisterMediaCardLongPress", _longPressContainerRef)
                    .AsTask()
                    .FireAndForget(Logger);
            }
            catch (Exception ex) when (ex is JSDisconnectedException or InvalidOperationException or JSException)
            {
            }
        }

        _longPressDotNetRef?.Dispose();
    }

    private string ResolvedPlaceholderIcon => PlaceholderIcon ?? Variant switch
    {
        MediaCardVariant.Cover => Phosphor.VinylRecord,
        _ => Phosphor.FilmSlate
    };

    private RenderFragment CoverVisual => builder =>
    {
        if (CoverContent is not null)
        {
            builder.AddContent(0, CoverContent);
            return;
        }

        var pictureUrl = CardPictureUrl;
        if (!string.IsNullOrEmpty(pictureUrl))
        {
            builder.OpenComponent<K7Image>(1);
            builder.AddAttribute(2, "Src", pictureUrl);
            builder.AddAttribute(3, "Alt", Model.Title);
            builder.AddAttribute(4, "Class", "rounded-lg");
            builder.AddAttribute(5, "Fluid", true);
            builder.AddAttribute(6, "ObjectFit", "cover");
            builder.AddAttribute(7, "Loading", ImageLoading);
            builder.AddAttribute(8, "LoadingMode", K7ImageLoadingMode.Css);
            builder.AddAttribute(9, "FallbackContent", CardPlaceholder);
            builder.CloseComponent();
            return;
        }

        builder.AddContent(9, CardPlaceholder);
    };
}
