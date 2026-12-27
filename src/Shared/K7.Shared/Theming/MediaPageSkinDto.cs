using K7.Shared.Enums;

namespace K7.Shared.Theming;

/// <summary>
/// How a media page shows: its hero, its poster and its lists. Either the settings shared by
/// every media page, or the ones a kind of page (movies, series) has of its own.
/// </summary>
public sealed record MediaPageSkinDto
{
    public MediaHeroStyle Hero { get; set; }
    public MediaHeroSize HeroSize { get; set; }
    public bool Poster { get; set; }

    /// <summary>
    /// The style of every row, for the settings stored before each row had its own
    /// (<see cref="GridRows"/>) and for the apps that only know this one.
    /// </summary>
    public MediaListStyle Lists { get; set; }
    public bool GridMore { get; set; }

    /// <summary>Hides the "Similar titles" row. Only movie and serie pages have one.</summary>
    public bool HideSimilar { get; set; }

    /// <summary>Hides the "From the same director" row. Only movie and serie pages have one.</summary>
    public bool HideSamePerson { get; set; }

    /// <summary>
    /// The other hidden rows. The two rows above keep their own member, which older apps read:
    /// ask <see cref="Shows"/>, not this.
    /// </summary>
    public MediaPageRows HiddenRows { get; set; }

    /// <summary>The rows that show as grids. Null, nothing was picked row by row: all of them follow <see cref="Lists"/>.</summary>
    public MediaPageRows? GridRows { get; set; }

    /// <summary>What stands behind the page of an album or of a playlist.</summary>
    public MediaPageBackground Background { get; set; }

    /// <summary>How a collection first shows its titles.</summary>
    public MediaPageView View { get; set; }

    /// <summary>
    /// The pages that show a list under a cover (albums, playlists, collections) have settings
    /// of their own only: the ones shared by the other pages are about a backdrop and rows of
    /// cards they do not have.
    /// </summary>
    public static bool StandsAlone(MediaPageKind kind) =>
        kind is MediaPageKind.Album or MediaPageKind.Playlist or MediaPageKind.Collection;

    /// <summary>What a page that <see cref="StandsAlone"/> shows until it is set up.</summary>
    public static MediaPageSkinDto BuiltIn(MediaPageKind kind) =>
        new() { Hero = kind is MediaPageKind.Collection ? MediaHeroStyle.Fade : MediaHeroStyle.Simple };

    /// <summary>The rows of a kind of page, in the order the page shows them.</summary>
    public static IReadOnlyList<MediaPageRows> RowsOf(MediaPageKind kind) => kind switch
    {
        MediaPageKind.Movie => [MediaPageRows.Cast, MediaPageRows.Reviews, MediaPageRows.Similar, MediaPageRows.SamePerson],
        MediaPageKind.Series => [MediaPageRows.Seasons, MediaPageRows.Cast, MediaPageRows.LinkedMovies, MediaPageRows.Reviews, MediaPageRows.Similar, MediaPageRows.SamePerson],
        MediaPageKind.Episode => [MediaPageRows.Episodes, MediaPageRows.Cast, MediaPageRows.Reviews],
        MediaPageKind.Person => [MediaPageRows.Discography, MediaPageRows.Filmography, MediaPageRows.KnownFor],
        MediaPageKind.Artist => [MediaPageRows.TopTracks, MediaPageRows.Albums, MediaPageRows.SimilarArtists, MediaPageRows.Members],
        _ => []
    };

    /// <summary>A page without this row would lead nowhere: it cannot be hidden.</summary>
    public static bool AlwaysShown(MediaPageRows row) => row is MediaPageRows.Seasons or MediaPageRows.Albums;

    /// <summary>The row can be a carousel or a grid. The top tracks are a list.</summary>
    public static bool HasStyle(MediaPageRows row) => row is not MediaPageRows.TopTracks;

    public bool Shows(MediaPageRows row) => AlwaysShown(row) || row switch
    {
        MediaPageRows.Similar => !HideSimilar,
        MediaPageRows.SamePerson => !HideSamePerson,
        _ => (HiddenRows & row) == 0
    };

    public void SetShown(MediaPageRows row, bool shown)
    {
        switch (row)
        {
            case MediaPageRows.Similar:
                HideSimilar = !shown;
                break;
            case MediaPageRows.SamePerson:
                HideSamePerson = !shown;
                break;
            default:
                HiddenRows = shown ? HiddenRows & ~row : HiddenRows | row;
                break;
        }
    }

    public bool IsGrid(MediaPageRows row) =>
        HasStyle(row) && (GridRows is { } grids ? (grids & row) != 0 : Lists == MediaListStyle.Grid);

    /// <summary>Picks the style of one row of a kind of page. The other rows keep theirs.</summary>
    public void SetGrid(MediaPageKind kind, MediaPageRows row, bool grid)
    {
        var styled = RowsOf(kind).Where(HasStyle).ToList();
        var grids = styled.Where(r => r == row ? grid : IsGrid(r)).Aggregate(MediaPageRows.None, (set, r) => set | r);
        GridRows = grids;
        Lists = styled.All(r => (grids & r) != 0) ? MediaListStyle.Grid : MediaListStyle.Carousel;
    }

    /// <summary>Takes the header of another page of the same family. Poster and rows stay.</summary>
    public void CopyHeaderFrom(MediaPageSkinDto other)
    {
        Hero = other.Hero;
        HeroSize = other.HeroSize;
        Background = other.Background;
    }

    /// <summary>Both give the same page: only what this kind of page shows counts.</summary>
    public bool LooksLike(MediaPageSkinDto other, MediaPageKind kind)
    {
        if (Hero != other.Hero)
            return false;

        return kind switch
        {
            MediaPageKind.Album or MediaPageKind.Playlist => Background == other.Background,
            MediaPageKind.Collection => View == other.View,
            _ => HeroSize == other.HeroSize
                && (Poster == other.Poster || !HasPoster(kind))
                && GridMore == other.GridMore
                && RowsOf(kind).All(row => Shows(row) == other.Shows(row) && IsGrid(row) == other.IsGrid(row))
        };
    }

    /// <summary>The pages that can show a poster next to the title.</summary>
    public static bool HasPoster(MediaPageKind kind) => kind is MediaPageKind.Movie or MediaPageKind.Series;
}
