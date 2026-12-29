using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Mappings;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Components;

public partial class HomeTvHero : IAsyncDisposable
{
    private readonly string?[] _layerUrls = [null, null];
    private readonly bool[] _layerSoft = [false, false];
    private readonly string?[] _layerColors = [null, null];
    private readonly HashSet<string> _failedLogos = [];
    private int _activeLayer;
    private int _swapGeneration;
    private bool _disposed;
    private bool _hasRequestedBackdrop;
    private MediaCardViewModel? _focused;
    private DebouncedActionRunner? _backdropSettleRunner;

    [Inject] private IJSRuntime JSRuntime { get; set; } = default!;
    [Inject] private IStringLocalizer<SharedResource> S { get; set; } = default!;

    [Parameter] public MediaCardViewModel? Model { get; set; }

    private MediaCardViewModel? DisplayModel => _focused ?? Model;

    protected override void OnInitialized()
    {
        _backdropSettleRunner = new DebouncedActionRunner(
            SwapBackdropIfNeededAsync,
            InvokeAsync,
            TvHeroFocusSettle.DelayMs);
    }

    protected override void OnParametersSet()
    {
        if (Model is null)
            return;

        if (_focused is null)
        {
            _focused = Model;
            RequestBackdropSwap();
            return;
        }

        if (_focused.Id == Model.Id)
        {
            var backdropChanged = !string.Equals(
                _focused.ResolveHeroBackdropUrl(),
                Model.ResolveHeroBackdropUrl(),
                StringComparison.Ordinal)
                || ShouldUseSoftBackdrop(_focused) != ShouldUseSoftBackdrop(Model);
            _focused = Model;
            if (backdropChanged)
                RequestBackdropSwap();
            return;
        }

        // Parent selected a different item (Explore TV hero).
        _focused = Model;
        RequestBackdropSwap();
    }

    /// <summary>
    /// Update the hero without a parent re-render (Home carousels stay mounted).
    /// Title and meta follow D-pad immediately. Backdrop decode waits until focus settles.
    /// </summary>
    public void ApplyFocusedItem(MediaCardViewModel item)
    {
        var sameId = _focused?.Id == item.Id;
        var sameBackdrop = sameId
            && string.Equals(
                item.ResolveHeroBackdropUrl(),
                _focused!.ResolveHeroBackdropUrl(),
                StringComparison.Ordinal)
            && ShouldUseSoftBackdrop(item) == ShouldUseSoftBackdrop(_focused);

        _focused = item;
        StateHasChanged();

        if (!sameBackdrop)
            RequestBackdropSwap();
    }

    private bool NeedsBackdropSwap()
    {
        var newUrl = DisplayModel?.ResolveHeroBackdropUrl();
        var newSoft = ShouldUseSoftBackdrop(DisplayModel);
        return newUrl != _layerUrls[_activeLayer] || newSoft != _layerSoft[_activeLayer];
    }

    private void RequestBackdropSwap()
    {
        if (_disposed || !NeedsBackdropSwap())
            return;

        if (!_hasRequestedBackdrop)
        {
            _hasRequestedBackdrop = true;
            _ = SwapBackdropIfNeededAsync();
            return;
        }

        _swapGeneration++;
        _backdropSettleRunner?.Schedule();
    }

    private async Task SwapBackdropIfNeededAsync()
    {
        if (_disposed)
            return;

        var newUrl = DisplayModel?.ResolveHeroBackdropUrl();
        var newSoft = ShouldUseSoftBackdrop(DisplayModel);
        if (newUrl == _layerUrls[_activeLayer] && newSoft == _layerSoft[_activeLayer])
            return;

        var newColor = DisplayModel?.BackdropColor;
        var targetLayer = 1 - _activeLayer;
        var generation = ++_swapGeneration;

        // Paint the incoming bitmap at opacity 0 first so progressive JPEG
        // bands stay hidden, then fade the layer in.
        _layerUrls[targetLayer] = newUrl;
        _layerSoft[targetLayer] = newSoft;
        _layerColors[targetLayer] = newColor;
        await InvokeAsync(StateHasChanged);

        if (!string.IsNullOrWhiteSpace(newUrl))
        {
            try
            {
                await JSRuntime.InvokeVoidAsync("K7.preloadImage", newUrl);
            }
            catch (JSDisconnectedException)
            {
                return;
            }
            catch (InvalidOperationException)
            {
                return;
            }
            catch (JSException)
            {
            }
        }

        if (_disposed || generation != _swapGeneration)
            return;

        _activeLayer = targetLayer;
        MediaBackdropMemory.SetOnScreen(newSoft ? null : newUrl);
        await InvokeAsync(StateHasChanged);
    }

    // The logo stands for the title when the media has one. A logo that fails to load gives the title back.
    private bool ShowsLogo(MediaCardViewModel model) =>
        !string.IsNullOrEmpty(model.LogoUrl) && !_failedLogos.Contains(model.LogoUrl);

    private void OnLogoFailed(MediaCardViewModel model)
    {
        if (model.LogoUrl is not null)
            _failedLogos.Add(model.LogoUrl);
    }

    private static bool ShouldShowSubtitle(MediaCardViewModel model)
    {
        if (string.IsNullOrEmpty(model.AdditionalInformations))
            return false;

        // Movies/series often put the year in AdditionalInformations for card footers.
        // The hero already shows ReleaseYear in the meta row.
        if (model.ReleaseYear is { } year
            && string.Equals(model.AdditionalInformations, year.ToString(), StringComparison.Ordinal))
            return false;

        return true;
    }

    private static bool ShouldUseSoftBackdrop(MediaCardViewModel? model)
    {
        if (model is null)
            return false;

        if (model.SoftHeroBackdrop)
            return true;

        // Manual cards (playlists, collections) may omit SoftHeroBackdrop.
        return model.Kind is MediaCardKind.Cover
            || model.MediaType is MediaType.MusicAlbum or MediaType.MusicTrack or MediaType.MusicArtist;
    }

    private static bool ShouldShowRuntime(MediaCardViewModel model) =>
        model.RuntimeMinutes is > 0
        && model.MediaType is MediaType.Movie or MediaType.Serie or MediaType.SerieSeason or MediaType.SerieEpisode;

    private string FormatRuntime(int minutes)
    {
        if (minutes >= 60)
            return S["DurationHoursMinutes", minutes / 60, minutes % 60];

        return S["DurationMinutes", minutes];
    }

    private static string TruncateOverview(string text, int maxLength = 360)
    {
        if (text.Length <= maxLength)
            return text;
        var truncated = text[..maxLength];
        var lastSpace = truncated.LastIndexOf(' ');
        if (lastSpace > maxLength / 2)
            truncated = truncated[..lastSpace];
        return truncated + "...";
    }

    public ValueTask DisposeAsync()
    {
        _disposed = true;
        _swapGeneration++;
        _backdropSettleRunner?.Dispose();
        _backdropSettleRunner = null;
        return ValueTask.CompletedTask;
    }
}
