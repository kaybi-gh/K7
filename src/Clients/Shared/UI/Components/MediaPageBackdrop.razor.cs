using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.UI.Helpers;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Components;

public partial class MediaPageBackdrop : IAsyncDisposable
{
    [Inject]
    private IJSRuntime JSRuntime { get; set; } = default!;

    [Parameter]
    public string? ImageUrl { get; set; }

    /// <summary>
    /// Optional full-resolution backdrop. Used when the window shows more pixels than the hero budget.
    /// </summary>
    [Parameter]
    public string? HighResImageUrl { get; set; }

    [Parameter]
    public string? SecondaryImageUrl { get; set; }

    [Parameter]
    public string? SecondaryHighResImageUrl { get; set; }

    [Parameter]
    public string? SecondaryImageKey { get; set; }

    [Parameter]
    public string? DominantColor { get; set; }

    [Parameter]
    public ElementReference ScrollTarget { get; set; }

    [Parameter]
    public bool ScrollFadeEnabled { get; set; } = true;

    [Parameter]
    public string Class { get; set; } = "";

    [Parameter]
    public int? SoftStillSourceWidth { get; set; }

    [Parameter]
    public int? SoftStillSourceHeight { get; set; }

    [Parameter]
    public double SoftStillMaxBlurPx { get; set; } = 10;

    [Parameter]
    public bool SoftStillBlurEnabled { get; set; }

    /// <summary>
    /// A picture given to <see cref="ApplyFocusedImage"/> is decoded and starts to fade in: the
    /// moment to change what goes with it, such as the color of the page.
    /// </summary>
    [Parameter]
    public EventCallback<string> OnFocusedImageShown { get; set; }

    private ElementReference _rootRef;
    private IJSObjectReference? _module;
    private bool _scrollAttached;
    private bool _softStillAttached;
    private bool _heroPickAttached;
    private string? _attachedSoftStillImageUrl;
    private string? _resolvedImageUrl;
    private string? _resolvedSecondaryImageUrl;
    private (string? Image, string? HighRes, string? Secondary, string? SecondaryHighRes) _resolvedInputs;
    private bool _hasResolvedInputs;
    // Decided once: the picture the page opens on was already on screen, a fade would blink.
    private bool? _opensOnKnownImage;
    // The home hero shows it right now: no wait for the decode either, the page would open on a
    // bare color for as long as its details take to build (0.2 to 0.9 s on a TV box).
    private bool _opensOnScreenImage;
    private readonly string?[] _layerUrls = [null, null];
    private readonly bool[] _layerSoft = [false, false];
    private int _activeLayer;
    private int _swapGeneration;
    private bool _focusedLayerVisible;
    private bool _hasRequestedFocusedSwap;
    private string? _pendingFocusedUrl;
    private bool _pendingFocusedSoft;
    private bool _hasPendingFocusedImage;
    private DebouncedActionRunner? _focusedLayerSettleRunner;
    private DotNetObjectReference<MediaPageBackdrop>? _dotNetRef;
    private volatile bool _disposed;
    // Viewport width from the last pick. A media page then picks its backdrop in the
    // first render, so the image request leaves with the page instead of after three interop
    // round trips that each waited behind the page build (seconds on a TV box). Unknown on the
    // first media page of a session: the capped image leaves at once, a wider window then
    // replaces it with the original.
    private static int? _lastViewportPictureWidth;

    private string KnownImageClass => (_opensOnKnownImage, _opensOnScreenImage) switch
    {
        (_, true) => "media-page-backdrop__image--known media-page-backdrop__image--on-screen",
        (true, _) => "media-page-backdrop__image--known",
        _ => ""
    };

    private string StyleAttribute => DominantColorCss.ToVariableStyle("--media-dominant-color", DominantColor);

    protected override void OnInitialized()
    {
        _focusedLayerSettleRunner = new DebouncedActionRunner(
            SwapPendingFocusedLayerAsync,
            InvokeAsync,
            TvHeroFocusSettle.DelayMs);
    }

    protected override async Task OnParametersSetAsync()
    {
        var inputs = (ImageUrl, HighResImageUrl, SecondaryImageUrl, SecondaryHighResImageUrl);
        if (!_hasResolvedInputs || inputs != _resolvedInputs)
        {
            var width = _lastViewportPictureWidth ?? 0;
            _resolvedImageUrl = PickHeroImageUrl(ImageUrl, HighResImageUrl, width);
            _resolvedSecondaryImageUrl = PickHeroImageUrl(SecondaryImageUrl, SecondaryHighResImageUrl, width);
            _resolvedInputs = inputs;
            _hasResolvedInputs = _lastViewportPictureWidth is not null;
            if (_opensOnKnownImage is null)
            {
                _opensOnKnownImage = MediaBackdropMemory.Contains(ImageUrl);
                _opensOnScreenImage = MediaBackdropMemory.IsOnScreen(_resolvedImageUrl);
            }
        }

        if (_disposed || _module is null)
            return;

        await RefreshResolvedUrlsAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_disposed)
            return;

        try
        {
            _module ??= await JSRuntime.InvokeAsync<IJSObjectReference>(
                "import", "./_content/K7.Clients.Shared.UI/js/mediaPageBackdrop.js");

            // Work on a local: DisposeAsync nulls _module while this method awaits, and a null
            // reference would surface as ArgumentNullException instead of a benign JS failure.
            if (_disposed || _module is not { } module)
                return;

            if (ScrollFadeEnabled && !_scrollAttached)
            {
                var attached = await module.InvokeAsync<bool>("attachScrollFade", ScrollTarget, _rootRef);
                if (_disposed)
                    return;
                if (attached)
                    _scrollAttached = true;
            }

            if (!_heroPickAttached)
            {
                _dotNetRef ??= DotNetObjectReference.Create(this);
                await module.InvokeVoidAsync(
                    "attachHeroImagePicker",
                    _rootRef,
                    _dotNetRef,
                    MetadataPictureDisplayHelper.HeroBackdropPixelBudget);
                if (_disposed)
                    return;
                _heroPickAttached = true;
            }

            await RefreshResolvedUrlsAsync();
            if (_disposed)
                return;

            await module.InvokeVoidAsync("bindDecodedImages", _rootRef);
            if (_disposed)
                return;

            if (_hasPendingFocusedImage)
            {
                var pendingUrl = _pendingFocusedUrl;
                var pendingSoft = _pendingFocusedSoft;
                _hasPendingFocusedImage = false;
                _hasRequestedFocusedSwap = true;
                await SwapFocusedLayerAsync(pendingUrl, pendingSoft);
            }

            var softStillUrl = _resolvedImageUrl ?? ImageUrl;
            if (SoftStillBlurEnabled
                && !string.IsNullOrEmpty(softStillUrl)
                && (!_softStillAttached || _attachedSoftStillImageUrl != softStillUrl))
            {
                if (_disposed)
                    return;

                await module.InvokeAsync<bool>(
                    "attachSoftStillBlur",
                    _rootRef,
                    softStillUrl,
                    SoftStillSourceWidth,
                    SoftStillSourceHeight,
                    SoftStillMaxBlurPx);

                if (_disposed)
                    return;

                _softStillAttached = true;
                _attachedSoftStillImageUrl = softStillUrl;
            }
        }
        catch (Exception ex) when (IsBenignJsInteropFailure(ex))
        {
            // Navigate away / WebView hide during native video: module may already be disposed.
        }
    }

    [JSInvokable]
    public Task OnHeroViewportChangedAsync() =>
        _disposed ? Task.CompletedTask : RefreshResolvedUrlsAsync(force: true);

    /// <summary>
    /// Crossfade a TV still without a parent re-render. Incoming JPEG is decoded
    /// off-screen first so D-pad moves do not paint progressive bands.
    /// Rapid focus changes debounce the decode so skipped cards are not fetched.
    /// </summary>
    public void ApplyFocusedImage(string? url, bool soft = false)
    {
        if (_disposed)
            return;

        _pendingFocusedUrl = url;
        _pendingFocusedSoft = soft;

        if (_module is null)
        {
            _hasPendingFocusedImage = true;
            return;
        }

        RequestFocusedLayerSwap();
    }

    private void RequestFocusedLayerSwap()
    {
        var url = _pendingFocusedUrl;
        var soft = _pendingFocusedSoft;

        if (string.IsNullOrEmpty(url))
        {
            _swapGeneration++;
            _ = SwapFocusedLayerAsync(url, soft);
            return;
        }

        if (!_hasRequestedFocusedSwap)
        {
            _hasRequestedFocusedSwap = true;
            _ = SwapFocusedLayerAsync(url, soft);
            return;
        }

        _swapGeneration++;
        _focusedLayerSettleRunner?.Schedule();
    }

    private Task SwapPendingFocusedLayerAsync() =>
        SwapFocusedLayerAsync(_pendingFocusedUrl, _pendingFocusedSoft);

    private async Task RefreshResolvedUrlsAsync(bool force = false)
    {
        if (_disposed || _module is null)
            return;

        // Parent re-renders (every D-pad focus on a detail page) used to cost two interop round
        // trips here for the same URLs. Only new inputs or a viewport change pick again.
        var inputs = (ImageUrl, HighResImageUrl, SecondaryImageUrl, SecondaryHighResImageUrl);
        if (!force && _hasResolvedInputs && inputs == _resolvedInputs)
            return;

        try
        {
            var width = await _module.InvokeAsync<int>("viewportPictureWidth");
            if (_disposed)
                return;

            _lastViewportPictureWidth = width;
            var primary = PickHeroImageUrl(ImageUrl, HighResImageUrl, width);
            var secondary = PickHeroImageUrl(SecondaryImageUrl, SecondaryHighResImageUrl, width);

            _resolvedInputs = inputs;
            _hasResolvedInputs = true;

            var primaryChanged = !string.Equals(primary, _resolvedImageUrl, StringComparison.Ordinal);
            var secondaryChanged = !string.Equals(secondary, _resolvedSecondaryImageUrl, StringComparison.Ordinal);
            if (!primaryChanged && !secondaryChanged)
                return;

            // Decode off-screen (opacity 0) then fade in via k7-img-decoded.
            // Do not wait here: the wash color is already visible and TV input
            // must not stall on a 1920px JPEG.
            if (primaryChanged)
            {
                _resolvedImageUrl = primary;
                await SafeStateHasChangedAsync();
            }

            if (secondaryChanged)
            {
                _resolvedSecondaryImageUrl = secondary;
                await SafeStateHasChangedAsync();
            }
        }
        catch (Exception ex) when (IsBenignJsInteropFailure(ex))
        {
        }
    }

    // The script counts the density of computer and tablet screens only: a 1080p TV with DPR 1.5 or 2
    // keeps the capped image (already fetched on Home) instead of decoding a 4K original on the UI thread.
    internal static string? PickHeroImageUrl(string? cappedUrl, string? highResUrl, int viewportPictureWidth)
    {
        if (string.IsNullOrEmpty(cappedUrl))
            return string.IsNullOrEmpty(highResUrl) ? null : highResUrl;

        if (string.IsNullOrEmpty(highResUrl) || highResUrl == cappedUrl)
            return cappedUrl;

        return viewportPictureWidth > MetadataPictureDisplayHelper.HeroBackdropPixelBudget ? highResUrl : cappedUrl;
    }

    private async Task SwapFocusedLayerAsync(string? url, bool soft)
    {
        if (_disposed)
            return;

        if (string.IsNullOrEmpty(url))
        {
            if (!_focusedLayerVisible && _layerUrls[0] is null && _layerUrls[1] is null)
                return;

            _swapGeneration++;
            _layerUrls[0] = null;
            _layerUrls[1] = null;
            _focusedLayerVisible = false;
            await SafeStateHasChangedAsync();
            return;
        }

        if (_focusedLayerVisible
            && url == _layerUrls[_activeLayer]
            && soft == _layerSoft[_activeLayer])
            return;

        var targetLayer = 1 - _activeLayer;
        var generation = ++_swapGeneration;

        _layerUrls[targetLayer] = url;
        _layerSoft[targetLayer] = soft;
        await SafeStateHasChangedAsync();

        try
        {
            await JSRuntime.InvokeVoidAsync("K7.preloadImage", url);
        }
        catch (Exception ex) when (IsBenignJsInteropFailure(ex))
        {
            return;
        }

        if (_disposed || generation != _swapGeneration)
            return;

        _activeLayer = targetLayer;
        _focusedLayerVisible = true;
        await SafeStateHasChangedAsync();
        await InvokeAsync(() => OnFocusedImageShown.InvokeAsync(url));
    }

    private async Task SafeStateHasChangedAsync()
    {
        if (_disposed)
            return;

        try
        {
            await InvokeAsync(StateHasChanged);
        }
        catch (Exception ex) when (IsBenignJsInteropFailure(ex) || ex is ObjectDisposedException)
        {
        }
    }

    private static bool IsBenignJsInteropFailure(Exception ex) =>
        ex is JSDisconnectedException
            or ObjectDisposedException
            or JSException
            or InvalidOperationException;

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        _disposed = true;
        _swapGeneration++;
        _hasPendingFocusedImage = false;
        _focusedLayerSettleRunner?.Dispose();
        _focusedLayerSettleRunner = null;

        var module = _module;
        _module = null;
        _scrollAttached = false;
        _softStillAttached = false;
        _heroPickAttached = false;

        if (module is not null)
        {
            try
            {
                await module.InvokeVoidAsync("dispose", _rootRef);
                await module.DisposeAsync();
            }
            catch (Exception ex) when (IsBenignJsInteropFailure(ex))
            {
            }
        }

        _dotNetRef?.Dispose();
        _dotNetRef = null;
    }
}
