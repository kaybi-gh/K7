using System.Globalization;
using K7.Shared.Enums;
using K7.Shared.Theming;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// The picture of one choice of the settings of a media page or of a player: a few large
/// shapes that only show what the choice changes. <see cref="SkinPreview"/> draws the page.
/// </summary>
public partial class SkinSketch
{
    // Heights of the bars of a waveform.
    private static readonly double[] _wave = [14, 24, 36, 22, 44, 30, 18, 40, 48, 26, 34, 20, 42, 28, 16, 32, 12];

    // A gradient is found by its id: two sketches of a page must not share one.
    private readonly string _fadeId = $"skin-sketch-{Guid.NewGuid():N}";

    private readonly string _blurId = $"skin-sketch-{Guid.NewGuid():N}";

    /// <summary>The value drawn: a choice of a player, a <see cref="MediaHeroStyle"/>, a <see cref="MediaHeroSize"/>, a <see cref="MediaPageView"/> or a <see cref="SeasonPageLayout"/>.</summary>
    [Parameter, EditorRequired] public Enum Choice { get; set; } = MediaHeroStyle.Fade;

    /// <summary>Under the header: lines, as on an album or a playlist, instead of cards.</summary>
    [Parameter] public bool Lines { get; set; }

    /// <summary>For a view of titles: draws the pictures of the grid, larger, instead of the view.</summary>
    [Parameter] public bool Pictures { get; set; }

    /// <summary>For the color of the controls: draws the video player instead of the music player.</summary>
    [Parameter] public bool Video { get; set; }

    /// <summary>The color picked for <see cref="PlayerAccent.Custom"/>.</summary>
    [Parameter] public string? Color { get; set; }

    /// <summary>For the progress of the music player: draws it around the cover.</summary>
    [Parameter] public bool Ring { get; set; }

    // A player is dark whatever the theme.
    private bool IsPlayer => Choice is AudioPlayerBackground or AudioLayoutChoice or AudioCoverChoice or AudioTitlePosition
        or AudioProgressChoice or PlayerAccent or VideoControlsLayout;

    private IEnumerable<Shape> Shapes => Choice switch
    {
        MediaHeroStyle hero => Hero(hero),
        MediaHeroSize size => Size(size),
        MediaPageView view => Pictures ? GridPictures(view) : View(view),
        SeasonPageLayout season => Season(season),
        MediaPageBackground background => PageBackground(background),
        AudioPlayerBackground background => Background(background),
        AudioLayoutChoice layout => Player(layout),
        AudioCoverChoice cover => cover is AudioCoverChoice.Ring
            ? PlainRing().Prepend(Stage)
            : [Stage, Image(36, 12, 48, 48, cover is AudioCoverChoice.Round ? 24 : 4)],
        AudioTitlePosition title => title is AudioTitlePosition.Above
            ? [Stage, Title(38, 7, 44), Image(40, 22, 40, 40)]
            : [Stage, Image(40, 9, 40, 40), Title(38, 56, 44)],
        AudioProgressChoice progress => (Ring ? AroundTheCover(progress) : InALine(progress)).Prepend(Stage),
        MiniPlayerPlacement mini => MiniPlayer(mini),
        VideoControlsLayout controls => VideoControls(controls),
        PlayerAccent accent => Video ? VideoAccent(accent) : AudioAccent(accent),
        _ => []
    };

    private IEnumerable<Shape> Hero(MediaHeroStyle hero)
    {
        IEnumerable<Shape> header = hero switch
        {
            MediaHeroStyle.Simple => [Image(10, 9, 28, 28), Title(45, 18)],
            MediaHeroStyle.Banner => [Image(8, 7, 104, 34, 6), Title(16, 26)],
            MediaHeroStyle.Cut => [Image(0, 0, 120, 40, 0), Title(10, 25)],
            _ => [new(Tone.Fading, 0, 0, 120, 52, 0), Title(10, 25)]
        };
        return header.Concat(Lines ? Rows(10, 51, 100, 3, 10) : Cards(49, 40));
    }

    private static IEnumerable<Shape> Size(MediaHeroSize size) => size switch
    {
        MediaHeroSize.Half => [Image(0, 0, 120, 38, 0), Title(10, 24), .. Cards(45, 40)],
        MediaHeroSize.Third => [Image(0, 0, 120, 23, 0), Title(10, 9), .. Cards(30, 17), .. Cards(53, 30)],
        _ => [Image(0, 0, 120, 72, 0), Title(10, 58)]
    };

    private static IEnumerable<Shape> View(MediaPageView view) => view switch
    {
        MediaPageView.List => Enumerable.Range(0, 3).SelectMany(i => new[] { Image(10, 9 + i * 20, 24, 15), new Shape(Tone.Title, 41, 14 + i * 20, 52 - i % 2 * 14, 5) }),
        MediaPageView.Table => Enumerable.Range(0, 4)
            .SelectMany(i => new[] { new Shape(Tone.Title, 10, 25 + i * 11, 42, 5), Rest(62, 25 + i * 11, 18, 5), Rest(92, 25 + i * 11, 18, 5) })
            .Prepend(Image(10, 9, 100, 9, 2)),
        _ => Enumerable.Range(0, 8).Select(i => Image(10 + i % 4 * 26, i > 3 ? 40 : 8, 22, 28))
    };

    private static IEnumerable<Shape> GridPictures(MediaPageView view) => view is MediaPageView.Gallery
        ? Enumerable.Range(0, 4).Select(i => Image(10 + i % 2 * 52, i > 1 ? 38 : 8, 48, 26))
        : Enumerable.Range(0, 3).Select(i => Image(12 + i * 34, 11, 28, 50));

    private static IEnumerable<Shape> Season(SeasonPageLayout season) => season is SeasonPageLayout.Grid
        ? Enumerable.Range(0, 6).Select(i => Image(10 + i % 3 * 35, i > 2 ? 38 : 11, 30, 20))
        : Enumerable.Range(0, 3).SelectMany(i => new[] { Image(10, 8 + i * 20, 30, 16), new Shape(Tone.Title, 47, 10 + i * 20, 40, 5), Rest(47, 18 + i * 20, 60, 4) });

    private static IEnumerable<Shape> Background(AudioPlayerBackground background)
    {
        IEnumerable<Shape> behind = background switch
        {
            AudioPlayerBackground.Blur => [new(Tone.Blurred, -20, -30, 96, 96, 0), new(Tone.Blurred, 44, 6, 96, 96, 0)],
            AudioPlayerBackground.Gradient => [new(Tone.Fading, 0, 0, 120, 72, 0)],
            _ => []
        };
        return [Stage, .. behind, new(Tone.Light, 45, 12, 30, 30, 3), Title(43, 49, 34) with { Height = 6 }, Rest(48, 59, 24, 4)];
    }

    private static IEnumerable<Shape> PageBackground(MediaPageBackground background)
    {
        IEnumerable<Shape> behind = background switch
        {
            MediaPageBackground.Wash => [new(Tone.Wash, 0, 0, 120, 72, 0)],
            MediaPageBackground.Blur => [new(Tone.Blurred, -20, -30, 96, 96, 0), new(Tone.Blurred, 44, 6, 96, 96, 0)],
            _ => []
        };
        return [.. behind, new(Tone.Light, 10, 9, 28, 28, 3), Title(45, 18), .. Rows(10, 48, 100, 2, 11)];
    }

    private static IEnumerable<Shape> Player(AudioLayoutChoice layout) => layout switch
    {
        AudioLayoutChoice.CenteredBelow => [Stage, Image(42, 7, 36, 36), Title(38, 48, 44) with { Height = 6 }, Rest(28, 60, 64, 4)],
        AudioLayoutChoice.CenteredAbove => [Stage, Title(38, 8, 44) with { Height = 6 }, Image(42, 19, 36, 36), Rest(28, 60, 64, 4)],
        _ => [Stage, Image(12, 18, 36, 36), Title(56, 23, 44), Rest(56, 36, 28, 4), Rest(56, 47, 52, 4)]
    };

    private static IEnumerable<Shape> InALine(AudioProgressChoice progress) => progress switch
    {
        AudioProgressChoice.Bar => [Rest(10, 33, 100, 6, 3), new(Tone.Light, 10, 33, 42, 6, 3)],
        AudioProgressChoice.WaveSolid => SolidWave(),
        _ => _wave.Select((height, i) => new Shape(i < 7 ? Tone.Light : Tone.Rest, 10 + i * 6, 36 - height / 2, 4, height))
    };

    private static IEnumerable<Shape> AroundTheCover(AudioProgressChoice progress) => progress switch
    {
        AudioProgressChoice.Bar => PlainRing(),
        AudioProgressChoice.WaveSolid => [Image(43, 19, 34, 34, 17), RingArea(Tone.Light, 0, 14), RingArea(Tone.Rest, 14, 34)],
        _ =>
        [
            Image(43, 19, 34, 34, 17),
            new(Tone.Rest, 34, 10, 52, 52, 26, 7, Bars(25)),
            new(Tone.Light, 34, 10, 52, 52, 26, 7, $"{Bars(10)} 0 60")
        ]
    };

    private static IEnumerable<Shape> PlainRing() =>
    [
        Image(41, 17, 38, 38, 19),
        new(Tone.Rest, 34, 10, 52, 52, 26, 3),
        new(Tone.Light, 34, 10, 52, 52, 26, 3, "40 60")
    ];

    // The wave of the line, twice around the cover.
    private static Shape RingArea(Tone tone, int from, int to)
    {
        const int Steps = 34;
        var steps = Enumerable.Range(from, to - from + 1).ToList();
        static string At(int step, int side)
        {
            var angle = 2 * Math.PI * step / Steps;
            var radius = 26 + side * _wave[step % _wave.Length] / 9;
            return $"{N(60 + radius * Math.Sin(angle))},{N(36 - radius * Math.Cos(angle))}";
        }

        var points = steps.Select(step => At(step, 1)).Concat(steps.AsEnumerable().Reverse().Select(step => At(step, -1)));
        return new Shape(tone, 0, 0, 0, 0, Path: $"M{string.Join(" L", points)} Z");
    }

    // Played up to the seventh bar, like the lines.
    private static IEnumerable<Shape> SolidWave() => [WaveArea(Tone.Light, 0, 7), WaveArea(Tone.Rest, 7, _wave.Length - 1)];

    private static Shape WaveArea(Tone tone, int from, int to)
    {
        var bars = Enumerable.Range(from, to - from + 1).ToList();
        var points = bars.Select(i => $"{N(12 + i * 6)},{N(36 - _wave[i] / 2)}")
            .Concat(bars.AsEnumerable().Reverse().Select(i => $"{N(12 + i * 6)},{N(36 + _wave[i] / 2)}"));
        return new Shape(tone, 0, 0, 0, 0, Path: $"M{string.Join(" L", points)} Z");
    }

    private static IEnumerable<Shape> MiniPlayer(MiniPlayerPlacement mini)
    {
        var inBar = mini is MiniPlayerPlacement.Auto;
        return
        [
            Rest(0, 0, 120, 14, 0),
            .. Cards(21, inBar ? 40 : 28),
            .. inBar
                ? new[] { Image(40, 3, 40, 8, 4) }
                : [Rest(5, 53, 110, 15, 5), Image(9, 56, 9, 9, 2), new(Tone.Title, 22, 58, 34, 4)]
        ];
    }

    private static IEnumerable<Shape> VideoControls(VideoControlsLayout controls) => controls is VideoControlsLayout.Stacked
        ? [Dim, Dot(10, 42), Dot(22, 42), Dot(90, 42), Dot(102, 42), Rest(10, 57, 100, 5), new(Tone.Title, 10, 57, 42, 5)]
        : [Dim, Dot(10, 52), Dot(22, 52), Rest(36, 53.5, 48, 5), new(Tone.Title, 36, 53.5, 20, 5), Dot(90, 52), Dot(102, 52)];

    private static IEnumerable<Shape> AudioAccent(PlayerAccent accent)
    {
        var tone = AccentTone(accent);
        return [Stage, new(accent is PlayerAccent.Auto ? Tone.Sample : Tone.Image, 10, 16, 40, 40, 3), Rest(60, 24, 50, 5), new(tone, 60, 24, 24, 5), new(tone, 76, 37, 18, 18, 9)];
    }

    private static IEnumerable<Shape> VideoAccent(PlayerAccent accent) =>
        [
            Dim,
            .. accent is PlayerAccent.Auto ? new[] { new Shape(Tone.Sample, 10, 9, 100, 30, 3) } : [],
            Rest(10, 48, 100, 7, 3),
            new(AccentTone(accent), 10, 48, 52, 7, 3)
        ];

    private static Tone AccentTone(PlayerAccent accent) => accent switch
    {
        PlayerAccent.Theme => Tone.Accent,
        PlayerAccent.Custom => Tone.Custom,
        _ => Tone.Sample
    };

    private static IEnumerable<Shape> Cards(double top, double height) =>
        Enumerable.Range(0, 4).Select(i => Rest(10 + i * 26, top, 22, height, 3));

    private static IEnumerable<Shape> Rows(double left, double top, double width, int count, double step) =>
        Enumerable.Range(0, count).Select(i => Rest(left, top + i * step, width, 5));

    // Bars around a ring, on a circle counted as 100.
    private static string Bars(int count) => string.Join(' ', Enumerable.Repeat("2 2", count));

    private static Shape Stage => new(Tone.Stage, 0, 0, 120, 72, 0);

    private static Shape Dim => new(Tone.Dim, 0, 0, 120, 72, 0);

    private static Shape Dot(double x, double y) => new(Tone.Title, x, y, 8, 8, 4);

    private static Shape Image(double x, double y, double width, double height, double radius = 3) => new(Tone.Image, x, y, width, height, radius);

    private static Shape Title(double x, double y, double width = 40) => new(Tone.Title, x, y, width, 8);

    private static Shape Rest(double x, double y, double width, double height, double radius = 2) => new(Tone.Rest, x, y, width, height, radius);

    private static string? ToneClass(Shape shape)
    {
        if (shape.Tone is Tone.Fading or Tone.Blurred)
            return null;

        var tone = $"skin-sketch__{shape.Tone.ToString().ToLowerInvariant()}";
        return shape.Stroke is 0 ? tone : $"{tone} skin-sketch__line";
    }

    private static string N(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private enum Tone
    {
        Image,
        Fading,
        Blurred,
        Wash,
        Dim,
        Light,
        Title,
        Rest,
        Accent,
        Sample,
        Custom,
        Stage
    }

    private sealed record Shape(Tone Tone, double X, double Y, double Width, double Height, double Radius = 2, double Stroke = 0, string? Dashes = null, string? Path = null);
}
