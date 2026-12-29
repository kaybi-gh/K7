using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using SkiaSharp;

namespace K7.Clients.MAUI.Controls.Video;

/// <summary>
/// Artwork of the player skin: poster next to the bottom controls and logo instead of the title.
/// Same settings and sizes as the web player. Anything that fails leaves the title in place.
/// </summary>
public sealed partial class NativeVideoPlayerOverlay
{
    private const double PosterLeft = 12;
    private const double PosterGap = 4;
    private const double PosterMinPlayerWidth = 600;
    private const double LogoMaxHeight = 56;
    private const double LogoMaxWidth = 320;
    private const string LocalFilePrefix = "https://k7-local-files/";

    private readonly Image _posterImage = new()
    {
        Aspect = Aspect.AspectFill,
        InputTransparent = true,
        IsVisible = false,
        HorizontalOptions = LayoutOptions.Start,
        VerticalOptions = LayoutOptions.End,
        Margin = new Thickness(PosterLeft, 0, 0, 16)
    };
    private readonly Image _logoImage = new()
    {
        Aspect = Aspect.AspectFit,
        InputTransparent = true,
        IsVisible = false,
        HorizontalOptions = LayoutOptions.Start,
        VerticalOptions = LayoutOptions.Center,
        Margin = new Thickness(12, 0, 0, 0)
    };
    private string? _posterUrl;
    private Size _posterSize;
    private Guid? _logoMediaId;
    private Size _logoSize;
    private Guid? _colorMediaId;
    private bool _colorLoaded;
    private string? _mediaColor;

    /// <summary>Loads what the skin asks for and drops the rest. Main thread only.</summary>
    private void RefreshSkinArtwork()
    {
        var skin = _theme?.Settings;
        var posterUrl = skin?.VideoPoster == true ? _player.Source?.CoverUrl : null;
        if (string.IsNullOrEmpty(posterUrl))
            posterUrl = null;
        if (posterUrl != _posterUrl)
        {
            _posterUrl = posterUrl;
            _posterImage.Source = null;
            if (posterUrl is not null)
                _ = LoadPosterAsync(posterUrl);
        }

        var logoMediaId = skin?.VideoLogo == true ? _player.Source?.MediaId : null;
        if (logoMediaId != _logoMediaId)
        {
            _logoMediaId = logoMediaId;
            _logoImage.Source = null;
            if (logoMediaId is { } mediaId)
                _ = LoadLogoAsync(mediaId);
        }

        RefreshProgressColor();
        LayoutSkinArtwork();
    }

    // Color of the progress and of the volume, the same as in the web player.
    private void RefreshProgressColor()
    {
        var mediaColor = _theme?.Settings.VideoAccent == PlayerAccent.Auto;
        var mediaId = mediaColor ? _player.Source?.MediaId : null;
        if (mediaId != _colorMediaId)
        {
            _colorMediaId = mediaId;
            _mediaColor = null;
            _colorLoaded = false;
            if (mediaId is { } id)
                _ = LoadMediaColorAsync(id);
        }

        ApplyProgressColor();
    }

    private void ApplyProgressColor()
    {
        Color? color = null;
        // White until the color of the media is known: another color first would show as a flash.
        if (_theme is not null && (_colorMediaId is null || _colorLoaded || _theme.Settings.VideoAccent != PlayerAccent.Auto))
        {
            Color.TryParse(
                PlayerAccentCss.VideoProgress(
                    _mediaColor,
                    _theme.Settings.AccentColor ?? _theme.Theme.Palette.Accent,
                    _theme.Settings.VideoAccent,
                    _theme.Settings.VideoAccentColor),
                out color);
        }

        NativeSeekBar.ProgressColor = color ?? NativeSeekBar.DefaultProgressColor;
        _seekBar.Invalidate();
        _volumeSlider.Invalidate();
    }

    private async Task LoadMediaColorAsync(Guid mediaId)
    {
        string? color = null;
        try
        {
            if (_mediaService is not null)
                color = PlayerAccentCss.MediaColor(await GetMediaOrSerieAsync(_mediaService, mediaId).ConfigureAwait(false));
        }
        catch (Exception ex)
        {
            NativeVideoDebug.Log("Media color load fail: " + ex.GetType().Name);
        }

        MainThread.BeginInvokeOnMainThread(() =>
        {
            // Another title started while this one was loading.
            if (_colorMediaId != mediaId)
                return;

            _mediaColor = color;
            _colorLoaded = true;
            ApplyProgressColor();
        });
    }

    // An episode has the logo and the color of its series.
    private static async Task<MediaDto?> GetMediaOrSerieAsync(IMediaService mediaService, Guid mediaId)
    {
        var media = await mediaService.GetMediaAsync(mediaId).ConfigureAwait(false);
        return media is SerieEpisodeDto episode
            ? await mediaService.GetMediaAsync(episode.SerieId).ConfigureAwait(false)
            : media;
    }

    private void LayoutSkinArtwork()
    {
        // Movie poster or episode still: each keeps its own shape.
        var showPoster = _posterImage.Source is not null && Width >= PosterMinPlayerWidth;
        var maxPosterHeight = _seekBarOnOwnLine ? 128.0 : 96.0;
        var posterScale = showPoster
            ? Math.Min(maxPosterHeight / _posterSize.Height, maxPosterHeight * 1.5 / _posterSize.Width)
            : 0;
        var posterWidth = _posterSize.Width * posterScale;
        var posterHeight = _posterSize.Height * posterScale;
        _posterImage.HeightRequest = posterHeight;
        _posterImage.WidthRequest = posterWidth;
        _posterImage.IsVisible = showPoster;

        var offset = showPoster ? PosterLeft + posterWidth + PosterGap : 0;
        _bottomBar.Margin = new Thickness(offset, 0, 0, 0);
        _volumePopover.Margin = new Thickness(52 + offset, 0, 0, 72);

        var showLogo = _logoImage.Source is not null;
        _logoImage.IsVisible = showLogo;
        _titleLabel.IsVisible = !showLogo;
        if (!showLogo)
            return;

        var maxWidth = Width > 0 ? Math.Min(LogoMaxWidth, Width * 0.4) : LogoMaxWidth;
        var scale = Math.Min(1, Math.Min(LogoMaxHeight / _logoSize.Height, maxWidth / _logoSize.Width));
        _logoImage.WidthRequest = _logoSize.Width * scale;
        _logoImage.HeightRequest = _logoSize.Height * scale;
    }

    private async Task LoadPosterAsync(string url)
    {
        try
        {
            var (bytes, size) = await DownloadArtworkAsync(url).ConfigureAwait(false);
            MainThread.BeginInvokeOnMainThread(() =>
            {
                // Another title started while this one was loading.
                if (_posterUrl != url)
                    return;

                _posterSize = size;
                _posterImage.Source = ImageSource.FromStream(() => new MemoryStream(bytes));
                LayoutSkinArtwork();
            });
        }
        catch (Exception ex)
        {
            NativeVideoDebug.Log("Poster load fail: " + ex.GetType().Name);
        }
    }

    private async Task LoadLogoAsync(Guid mediaId)
    {
        try
        {
            if (_mediaService is null || _server is null)
                return;

            var media = await GetMediaOrSerieAsync(_mediaService, mediaId).ConfigureAwait(false);
            var path = media?.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Logo)?
                .GetUri(MetadataPictureSize.Medium)?.OriginalString;
            var url = _server.GetAbsoluteUri(path)?.AbsoluteUri;
            if (string.IsNullOrEmpty(url))
                return;

            var (bytes, size) = await DownloadArtworkAsync(url).ConfigureAwait(false);
            MainThread.BeginInvokeOnMainThread(() =>
            {
                if (_logoMediaId != mediaId)
                    return;

                _logoSize = size;
                _logoImage.Source = ImageSource.FromStream(() => new MemoryStream(bytes));
                LayoutSkinArtwork();
            });
        }
        catch (Exception ex)
        {
            NativeVideoDebug.Log("Logo load fail: " + ex.GetType().Name);
        }
    }

    /// <summary>
    /// Decoded here and handed over as PNG: the platforms do not all read the formats of the server,
    /// and a file that cannot be read must not replace the title.
    /// </summary>
    private async Task<(byte[] Bytes, Size Size)> DownloadArtworkAsync(string url)
    {
        byte[] source;
        if (url.StartsWith(LocalFilePrefix, StringComparison.OrdinalIgnoreCase))
        {
            // Host of the WebView only: read the downloaded file itself.
            var relative = Uri.UnescapeDataString(url[LocalFilePrefix.Length..]);
            source = await File.ReadAllBytesAsync(
                System.IO.Path.Combine(FileSystem.AppDataDirectory, "downloads", relative)).ConfigureAwait(false);
        }
        else if (_server?.HttpClient is { } shared && _server.GetAbsoluteUri("/")?.Host == new Uri(url).Host)
        {
            source = await shared.GetByteArrayAsync(url).ConfigureAwait(false);
        }
        else
        {
            // Not the server: never send it the credentials of the shared client.
            using var client = new HttpClient();
            source = await client.GetByteArrayAsync(url).ConfigureAwait(false);
        }

        using var bitmap = SKBitmap.Decode(source)
            ?? throw new InvalidOperationException("artwork decode failed");
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return (data.ToArray(), new Size(bitmap.Width, bitmap.Height));
    }
}
