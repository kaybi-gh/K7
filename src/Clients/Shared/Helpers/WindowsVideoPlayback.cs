namespace K7.Clients.Shared.Helpers;

/// <summary>
/// Windows and Linux MAUI: LibVLC for muxed Direct Play; Video.js for HLS transcode
/// (WebView2 / WebKitGTK). Web WASM always uses Video.js. See docs/dev/video-playback.md.
/// </summary>
public static class WindowsVideoPlayback
{
    /// <summary>
    /// True when this host should decode HLS in the WebView Video.js element.
    /// Android, iOS, and Mac play HLS in ExoPlayer or AVPlayer and must not mount that element.
    /// </summary>
    public static bool ShouldUseWebVideoPlayer(string? mimeType, string? url) =>
        StreamingSourceKind.IsHls(mimeType, url) && DecodesHlsInWebView;

    /// <summary>
    /// True when the current stream should decode in LibVLC (muxed direct-stream / local file).
    /// </summary>
    public static bool ShouldUseLibVlc(string? mimeType, string? url) =>
        !string.IsNullOrEmpty(url) && !StreamingSourceKind.IsHls(mimeType, url);

    private static bool DecodesHlsInWebView =>
        !OperatingSystem.IsAndroid()
        && !OperatingSystem.IsIOS()
        && !OperatingSystem.IsMacCatalyst();
}
