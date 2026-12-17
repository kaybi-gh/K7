using K7.Clients.Shared.Interfaces;
using Microsoft.JSInterop;

namespace K7.Clients.Web.Services;

/// <summary>
/// ICastService implementation for Blazor WebAssembly using Google Cast SDK via JS interop.
/// </summary>
internal sealed class WebCastService : ICastService, IAsyncDisposable
{
    private readonly IJSRuntime _jsRuntime;
    private DotNetObjectReference<WebCastService>? _dotNetRef;
    private readonly List<CastDeviceInfo> _devices = [];
    private bool _initialized;

    public bool IsAvailable { get; private set; }
    public bool IsLocalNetworkDenied => false;
    public bool ListsDevices => false;
    public bool IsCasting { get; private set; }
    public IReadOnlyList<CastDeviceInfo> DiscoveredDevices => _devices;

    public event Action? StateChanged;
#pragma warning disable CS0067 // Event is never used - required by ICastService interface, discovery not applicable for web
    public event Action<IReadOnlyList<CastDeviceInfo>>? DevicesDiscovered;
#pragma warning restore CS0067
    public event Action<CastMediaStatus>? MediaStatusUpdated;

    public WebCastService(IJSRuntime jsRuntime)
    {
        _jsRuntime = jsRuntime;
    }

    public async Task StartDiscoveryAsync()
    {
        // Every Play on device picker calls this. Initialize once: starting over would drop
        // the running cast session, and K7 could no longer control it.
        if (_initialized)
            return;

        _dotNetRef ??= DotNetObjectReference.Create(this);
        _initialized = await _jsRuntime.InvokeAsync<bool>("K7Cast.init", _dotNetRef);
        IsAvailable = _initialized;
        StateChanged?.Invoke();
    }

    public async Task StopDiscoveryAsync()
    {
        await ReleaseDotNetRefAsync();
        _initialized = false;
        IsAvailable = false;
        IsCasting = false;
        StateChanged?.Invoke();
    }

    public async Task<bool> CastAsync(CastMediaRequest request)
    {
        // A reload in the running session (new audio track) must not open the picker again.
        var hasSession = await _jsRuntime.InvokeAsync<bool>("K7Cast.isCasting");
        if (!hasSession && !await _jsRuntime.InvokeAsync<bool>("K7Cast.requestSession"))
            return false;

        // The receiver may refuse the stream: only a loaded media counts as a cast.
        return await _jsRuntime.InvokeAsync<bool>("K7Cast.castMedia",
            request.StreamUrl,
            request.ContentType,
            request.Title,
            request.Subtitle,
            request.ThumbnailUrl,
            request.Duration,
            request.StartPosition,
            request.TextTracks.Select(t => new { id = t.Id, url = t.Url, language = t.Language, name = t.Name }).ToArray(),
            request.TextStyle is { } style
                ? new
                {
                    foregroundColor = style.ForegroundColor,
                    backgroundColor = style.BackgroundColor,
                    edgeType = style.Edge == CastTextEdge.DropShadow ? "DROP_SHADOW" : "NONE",
                    edgeColor = style.EdgeColor,
                    fontScale = style.FontScale,
                    fontGenericFamily = style.Font switch
                    {
                        CastTextFont.Serif => "SERIF",
                        CastTextFont.Monospace => "MONOSPACED_SANS_SERIF",
                        _ => "SANS_SERIF"
                    }
                }
                : null);
    }

    public async Task StopCastingAsync()
    {
        await _jsRuntime.InvokeVoidAsync("K7Cast.stopCasting");
        IsCasting = false;
        StateChanged?.Invoke();
    }

    public async Task SendTransportCommandAsync(CastTransportCommand command)
    {
        switch (command)
        {
            case CastTransportCommand.Play:
                await _jsRuntime.InvokeVoidAsync("K7Cast.play");
                break;
            case CastTransportCommand.Pause:
                await _jsRuntime.InvokeVoidAsync("K7Cast.pause");
                break;
            case CastTransportCommand.Stop:
                await _jsRuntime.InvokeVoidAsync("K7Cast.stop");
                break;
        }
    }

    public async Task SeekAsync(double positionSeconds) =>
        await _jsRuntime.InvokeVoidAsync("K7Cast.seek", positionSeconds);

    public async Task SetVolumeAsync(double volume) =>
        await _jsRuntime.InvokeVoidAsync("K7Cast.setVolume", volume);

    public async Task<bool> SetActiveTextTrackAsync(int? trackId) =>
        await _jsRuntime.InvokeAsync<bool>("K7Cast.setActiveTextTrack", trackId);

    [JSInvokable]
    public void OnCastInitialized()
    {
        IsAvailable = true;
        StateChanged?.Invoke();
    }

    [JSInvokable]
    public void OnReceiverAvailabilityChanged(bool available)
    {
        IsAvailable = available;
        StateChanged?.Invoke();
    }

    [JSInvokable]
    public void OnCastStateChanged(bool isCasting)
    {
        IsCasting = isCasting;
        StateChanged?.Invoke();
    }

    [JSInvokable]
    public void OnMediaLoaded()
    {
        IsCasting = true;
        StateChanged?.Invoke();
    }

    [JSInvokable]
    public void OnMediaError(string error)
    {
        IsCasting = false;
        StateChanged?.Invoke();
    }

    [JSInvokable]
    public void OnMediaStatusUpdate(string state, double position, double duration, double volume)
    {
        MediaStatusUpdated?.Invoke(new CastMediaStatus(state, position, duration, volume));
    }

    public async ValueTask DisposeAsync()
    {
        await ReleaseDotNetRefAsync();
    }

    private async Task ReleaseDotNetRefAsync()
    {
        if (_dotNetRef is null)
            return;

        await _jsRuntime.InvokeVoidAsync("K7Cast.dispose");
        _dotNetRef.Dispose();
        _dotNetRef = null;
    }
}
