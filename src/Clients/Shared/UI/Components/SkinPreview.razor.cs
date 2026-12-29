using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Enums;
using K7.Shared.Theming;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// A small drawing of a media page or of a player with the skin settings applied, shown next
/// to those settings so a change is seen without leaving the page. It is a sketch made of
/// blocks, not the real page or player: nothing is loaded and nothing plays. It takes the shape
/// of the device the settings are for: a phone is drawn upright, with the layout phones keep.
/// </summary>
public partial class SkinPreview
{
    // Lines of a grid that is not limited: enough to tell it from a limited one.
    private const int GridLines = 3;

    // Heights of the bars of the sample waveform, 0 to 1.
    private static readonly float[] WaveBars =
    [
        0.3f, 0.5f, 0.8f, 0.6f, 0.9f, 0.4f, 0.7f, 1f, 0.6f, 0.35f, 0.55f, 0.85f,
        0.7f, 0.45f, 0.9f, 0.65f, 0.3f, 0.5f, 0.75f, 0.95f, 0.6f, 0.4f, 0.7f, 0.5f,
        0.85f, 0.6f, 0.35f, 0.55f, 0.8f, 0.45f, 0.65f, 0.3f
    ];

    // The lines of the ring are drawn by the styles, the filled shape by the helper of the player.
    private string? SolidRingMask => Settings is { AudioSeek: AudioSeekStyle.Ring, AudioWaveform: AudioWaveformStyle.Solid }
        ? $"{WaveformRing.MaskStyle(WaveBars, AudioWaveformStyle.Solid)} -webkit-mask-composite: source-over; mask-composite: add;"
        : null;

    [Parameter, EditorRequired] public SkinPreviewKind Kind { get; set; }

    /// <summary>The settings to draw. Only the ones of <see cref="Kind"/> are read.</summary>
    [Parameter, EditorRequired] public AppearanceSettingsDto Settings { get; set; } = new();

    /// <summary>
    /// The device the settings are for. A phone gets an upright sketch of its stacked page, and
    /// the options that do not reach a device (the poster on a phone, grids on TV) are not drawn.
    /// </summary>
    [Parameter] public DeviceType Device { get; set; } = DeviceType.Unknown;

    /// <summary>The kind of media page to draw. Null draws the settings shared by all of them.</summary>
    [Parameter] public MediaPageKind? PageKind { get; set; }

    /// <summary>
    /// The row whose setting just changed: the sketch scrolls to it and marks its title. Null,
    /// it shows the top of the page.
    /// </summary>
    [Parameter] public MediaPageRows? PickedRow { get; set; }

    /// <summary>Text standing for the title of the movie or of the track.</summary>
    [Parameter] public string SampleTitle { get; set; } = "";

    /// <summary>What the drawing is, for assistive technologies.</summary>
    [Parameter] public string? AriaLabel { get; set; }

    private const string PosterCard = "";
    private const string RoundCard = "sp-card--round";
    private const string WideCard = "sp-card--wide";
    private const string SquareCard = "sp-card--square";
    private const string TextCard = "sp-card--text";

    private ElementReference _root;
    private MediaPageRows? _shownRow;

    [Inject] private IJSRuntime JS { get; set; } = default!;

    private bool IsPhone => Device == DeviceType.Phone;

    private bool IsSeason => PageKind == MediaPageKind.Season;

    // The page of a season: its title then a list or a grid of episodes, unless it is the
    // immersive page with its carousel.
    private bool SeasonUnderTitle => Kind == SkinPreviewKind.MediaPage && IsSeason && !SkinClasses.SeasonImmersive(Settings, Device);

    private bool SeasonGrid => SkinClasses.SeasonLayout(Settings, Device) == SeasonPageLayout.Grid;

    private MediaPageSkinDto Page => Settings.PageSkin(PageKind);

    // The rows of the page that are shown, in its order. The immersive page of a season only
    // has its episodes, always as a carousel.
    private IEnumerable<MediaPageRows> PageRows => IsSeason
        ? [MediaPageRows.Episodes]
        : MediaPageSkinDto.RowsOf(PageKind ?? MediaPageKind.Movie).Where(Page.Shows);

    private bool IsGrid(MediaPageRows row) => !IsSeason && Page.IsGrid(row);

    private static string CardOf(MediaPageRows row) => row switch
    {
        MediaPageRows.Cast or MediaPageRows.SimilarArtists or MediaPageRows.Members => RoundCard,
        MediaPageRows.Episodes => WideCard,
        MediaPageRows.Albums or MediaPageRows.Discography => SquareCard,
        MediaPageRows.Reviews => TextCard,
        _ => PosterCard
    };

    // Cards on one line of the sketch.
    private int ColumnsOf(MediaPageRows row) => CardOf(row) switch
    {
        RoundCard => IsPhone ? 4 : 12,
        WideCard => IsPhone ? 2 : 6,
        SquareCard => IsPhone ? 3 : 9,
        TextCard => IsPhone ? 1 : 4,
        _ => IsPhone ? 4 : 10
    };

    // A carousel goes past the edge, a grid shows every card on several lines.
    private int CountOf(MediaPageRows row) => IsGrid(row)
        ? ColumnsOf(row) * (Page.GridMore ? SkinClasses.GridRowLimit : GridLines)
        : ColumnsOf(row) + 1;

    // No room for the poster next to the title on a phone.
    private bool PagePoster => !IsPhone && !IsSeason && (PageKind is null || MediaPageSkinDto.HasPoster(PageKind.Value)) && SkinClasses.PagePoster(Settings, Device, PageKind);

    // Albums, playlists and collections: a cover and a list, not a backdrop and rows of cards.
    private bool IsListPage => PageKind is { } kind && MediaPageSkinDto.StandsAlone(kind);

    private MediaPageView TitlesView => Settings.PageSkin(PageKind).View;

    private bool TitlesAsCards => PageKind == MediaPageKind.Collection && TitlesView is MediaPageView.Grid or MediaPageView.Gallery;

    // The frame of the pages with a list under a header, the page of a season among them.
    private string ListClasses =>
        Join("skin-preview--list", SkinClasses.ListPage(Settings, Device, PageKind!.Value).Replace("list-page--", "sp-list--"));

    private string PageClass => IsListPage
        ? $"skin-preview--page {ListClasses}"
        : IsSeason
        ? SeasonUnderTitle ? $"skin-preview--page skin-preview--season-list {ListClasses}" : "skin-preview--page skin-preview--season"
        : Join(
        "skin-preview--page",
        SkinClasses.PageHero(Settings, Device, PageKind) switch
        {
            MediaHeroStyle.Cut => "skin-preview--hero-cut",
            MediaHeroStyle.Banner => "skin-preview--hero-banner",
            _ => null
        },
        SkinClasses.PageHeroSize(Settings, Device, PageKind) switch
        {
            MediaHeroSize.Half => "skin-preview--size-half",
            MediaHeroSize.Third => "skin-preview--size-third",
            _ => null
        });

    // Before the first color is picked, the theme gives its own, as in the players.
    private string? AccentStyle => Kind switch
    {
        SkinPreviewKind.AudioPlayer when Settings.AudioAccent is PlayerAccent.Custom => $"--sp-accent: {Settings.AudioAccentColor ?? "var(--color-accent)"};",
        SkinPreviewKind.VideoPlayer when Settings.VideoAccent is PlayerAccent.Custom => $"--sp-accent: {Settings.VideoAccentColor ?? "var(--color-accent)"};",
        _ => null
    };

    // A video plays with the phone on its side: only pages and the music player stand upright.
    private string RootClass => Join(
        IsPhone && Kind != SkinPreviewKind.VideoPlayer ? "skin-preview--phone" : null,
        Device == DeviceType.Tablet && Kind == SkinPreviewKind.MediaPage ? "skin-preview--tablet" : null,
        Kind switch
        {
            SkinPreviewKind.MediaPage => PageClass,
            SkinPreviewKind.AudioPlayer =>
                $"skin-preview--audio {SkinClasses.AudioPlayer(Settings).Replace("fullscreen-player--", "sp-audio--")}",
            _ =>
                $"skin-preview--video {SkinClasses.VideoControls(Settings).Replace("video-controls--", "sp-video--")}"
        });

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // Again on each render of a picked row: what is above it may have changed height.
        if (PickedRow is null && _shownRow is null)
            return;

        _shownRow = PickedRow;
        try
        {
            await using var module = await JS.InvokeAsync<IJSObjectReference>("import", "./_content/K7.Clients.Shared.UI/js/skinPreview.js");
            await module.InvokeVoidAsync("showRow", _root);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or TaskCanceledException or ObjectDisposedException)
        {
            // The sketch stays where it was.
        }
    }

    private static string Join(params string?[] classes) => string.Join(' ', classes.Where(c => c is not null));
}
