using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Enums;
using K7.Shared.Theming;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// The settings of the media pages, one kind of page at a time: a sketch of the page that stays
/// in view, its header, then its content row by row. It shows the settings it is given and tells
/// what changes: <see cref="AppearanceSettingsPanel"/> knows whose they are and saves them.
/// </summary>
public partial class MediaPageSettings
{
    private static readonly MediaPageKind[] _heroKinds =
        [MediaPageKind.Movie, MediaPageKind.Series, MediaPageKind.Episode, MediaPageKind.Person, MediaPageKind.Artist];

    private static readonly MediaPageKind[] _listKinds = [MediaPageKind.Album, MediaPageKind.Playlist];

    private readonly HashSet<MediaPageKind> _copied = [];
    private MediaPageRows? _pickedRow;
    private bool _copying;

    /// <summary>What the picked devices show.</summary>
    [Parameter, EditorRequired] public AppearanceSettingsDto Settings { get; set; } = new();

    /// <summary>The kind of page being set up.</summary>
    [Parameter] public MediaPageKind Kind { get; set; }

    [Parameter] public EventCallback<MediaPageKind> KindChanged { get; set; }

    /// <summary>The devices being set up. Unknown stands for all of them.</summary>
    [Parameter] public DeviceType Scope { get; set; }

    [Parameter] public EventCallback<DeviceType> ScopeChanged { get; set; }

    /// <summary>The page has settings of its own on these devices: they can be reset.</summary>
    [Parameter] public bool CustomizedHere { get; set; }

    /// <summary>The page has settings of its own, on any device. Marks it in the list of pages.</summary>
    [Parameter] public Func<MediaPageKind, bool> IsCustomized { get; set; } = _ => false;

    /// <summary>The look on screen is not the one this device keeps.</summary>
    [Parameter] public bool PreviewOnly { get; set; }

    /// <summary>A change to one kind of page.</summary>
    [Parameter] public EventCallback<MediaPageChange> OnChange { get; set; }

    [Parameter] public EventCallback<MediaPageKind> OnReset { get; set; }

    private MediaPageSkinDto Page => Settings.PageSkin(Kind);

    private bool StandsAlone => MediaPageSkinDto.StandsAlone(Kind);

    private bool IsList => _listKinds.Contains(Kind);

    private bool HasGrid => MediaPageSkinDto.RowsOf(Kind).Any(row => Page.Shows(row) && Page.IsGrid(row));

    // A TV has no page for one episode: picking an episode plays it.
    private IEnumerable<(string Family, MediaPageKind[] Kinds)> Families =>
    [
        ("Video", Scope is DeviceType.TV
            ? [MediaPageKind.Movie, MediaPageKind.Series, MediaPageKind.Season]
            : [MediaPageKind.Movie, MediaPageKind.Series, MediaPageKind.Season, MediaPageKind.Episode]),
        ("Music", [MediaPageKind.Artist, MediaPageKind.Album, MediaPageKind.Playlist]),
        ("Other", [MediaPageKind.Person, MediaPageKind.Collection])
    ];

    // The pages whose header has the same choices.
    private IReadOnlyList<MediaPageKind> Mates =>
        [.. (IsList ? _listKinds : StandsAlone ? [] : _heroKinds).Where(kind => kind != Kind && !(Scope is DeviceType.TV && kind is MediaPageKind.Episode))];

    private string Note => L[(Kind, Scope, CustomizedHere) switch
    {
        (MediaPageKind.Season, DeviceType.TV, _) => "MediaPageNote_SeasonTv",
        (_, DeviceType.Unknown, true) => "MediaPageNote_Own",
        (_, DeviceType.Unknown, false) => "MediaPageNote_Default",
        (_, _, true) => "MediaPageNote_OwnDevice",
        _ => "MediaPageNote_Follows"
    }];

    // A phone has no table: the page shows its grid there.
    private MediaPageView ShownView => Page.View switch
    {
        MediaPageView.List => MediaPageView.List,
        MediaPageView.Table when Scope is not DeviceType.Phone => MediaPageView.Table,
        _ => MediaPageView.Grid
    };

    private IReadOnlyList<ButtonGroupOption<bool>> StyleOptions =>
    [
        new(false, L["MediaPageLists_Carousel"], Phosphor.Slideshow, L["MediaPageLists_Carousel"]),
        new(true, L["MediaPageLists_Grid"], Phosphor.SquaresFour, L["MediaPageLists_Grid"])
    ];

    private IReadOnlyList<PictureChoiceOption<MediaHeroStyle>> HeroOptions =>
        [.. SkinClasses.HeroStyles(Kind).Select(style => Option(style, $"MediaPageHero_{style}"))];

    private IReadOnlyList<PictureChoiceOption<MediaHeroSize>> SizeOptions =>
        [.. new[] { MediaHeroSize.Full, MediaHeroSize.Half, MediaHeroSize.Third }.Select(size => Option(size, $"MediaPageHeroSize_{size}"))];

    private IReadOnlyList<PictureChoiceOption<MediaPageBackground>> BackgroundOptions =>
        [.. new[] { MediaPageBackground.Theme, MediaPageBackground.Wash, MediaPageBackground.Blur }.Select(background => Option(background, $"MediaPageBackground_{background}"))];

    private IReadOnlyList<PictureChoiceOption<SeasonPageLayout>> SeasonOptions =>
        [.. SkinClasses.SeasonLayouts(DeviceType.Desktop).Select(layout => Option(layout, $"SeasonPage_{layout}"))];

    private IReadOnlyList<PictureChoiceOption<MediaPageView>> ViewOptions =>
    [
        Option(MediaPageView.Grid, "MediaPageView_Grid"),
        Option(MediaPageView.List, "MediaPageView_List"),
        .. Scope is DeviceType.Phone ? [] : new[] { Option(MediaPageView.Table, "MediaPageView_Table") }
    ];

    private IReadOnlyList<PictureChoiceOption<MediaPageView>> PictureOptions =>
    [
        Option(MediaPageView.Grid, "MediaPagePictures_Posters", pictures: true),
        Option(MediaPageView.Gallery, "MediaPagePictures_Wide", pictures: true)
    ];

    private string KindName(MediaPageKind kind) => L[$"MediaPageKind_{kind}"];

    // The row is named after what it holds: the director of a movie, the creator of a series.
    private string RowName(MediaPageRows row) =>
        L[row is MediaPageRows.SamePerson ? $"MediaPageRow_SamePerson_{Kind}" : $"MediaPageRow_{row}"];

    private PictureChoiceOption<TValue> Option<TValue>(TValue value, string label, bool pictures = false) where TValue : struct, Enum =>
        new(value, L[label], builder =>
        {
            builder.OpenComponent<SkinSketch>(0);
            builder.AddComponentParameter(1, nameof(SkinSketch.Choice), (Enum)value);
            builder.AddComponentParameter(2, nameof(SkinSketch.Lines), IsList);
            builder.AddComponentParameter(3, nameof(SkinSketch.Pictures), pictures);
            builder.CloseComponent();
        });

    private Task OnKindChanged(MediaPageKind kind)
    {
        _pickedRow = null;
        _copying = false;
        _copied.Clear();
        return KindChanged.InvokeAsync(kind);
    }

    private Task OnScopeChanged(DeviceType scope)
    {
        _pickedRow = null;
        _copied.Clear();
        return ScopeChanged.InvokeAsync(scope);
    }

    private void ToggleCopy()
    {
        _copying = !_copying;
        _copied.Clear();
    }

    private Task ChangePageAsync(Action<MediaPageSkinDto> change)
    {
        _pickedRow = null;
        _copied.Clear();
        return OnChange.InvokeAsync(MediaPageChange.OfPage(Kind, change));
    }

    private Task ChangeRowAsync(MediaPageRows? row, Action<MediaPageSkinDto> change)
    {
        _pickedRow = row;
        return OnChange.InvokeAsync(MediaPageChange.OfPage(Kind, change));
    }

    private Task ChangeAsync(Action<AppearanceSettingsDto> change) => OnChange.InvokeAsync(new MediaPageChange(Kind, change));

    private async Task CopyHeaderAsync(MediaPageKind mate)
    {
        var header = Page with { };
        await OnChange.InvokeAsync(MediaPageChange.OfPage(mate, page => page.CopyHeaderFrom(header)));
        _copied.Add(mate);
    }
}

/// <summary>A change to the settings of one kind of media page.</summary>
public sealed record MediaPageChange(MediaPageKind Kind, Action<AppearanceSettingsDto> Apply)
{
    /// <summary>A change to the page itself. A season has no such settings: its layout is on the set.</summary>
    public static MediaPageChange OfPage(MediaPageKind kind, Action<MediaPageSkinDto> change) => new(kind, settings =>
    {
        settings.CopyPageFrom(settings, kind);
        change(settings.MediaPageOverrides[kind]);
    });
}
