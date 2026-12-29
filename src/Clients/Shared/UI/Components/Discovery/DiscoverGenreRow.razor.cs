using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Discovery;

/// <summary>
/// The genres of one tab of the Discover page as a carousel of lines. Each card opens
/// the Browse view (<see cref="DiscoverBrowseRoutes"/>) on the kind of the tab, filtered on the
/// genre. The card takes a tone and an icon from the genre (<see cref="DiscoverGenreTones"/>, <see cref="DiscoverGenreIcons"/>).
/// Nothing shows without a genre.
/// </summary>
public partial class DiscoverGenreRow
{
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    /// <summary>Placeholders with the size of the cards, while the genres load.</summary>
    [Parameter] public bool Skeleton { get; set; }

    /// <summary>The title of the carousel.</summary>
    [Parameter] public string Title { get; set; } = string.Empty;

    /// <summary>Movies, series or albums (<see cref="MediaType.MusicAlbum"/>): the kind the Browse view opens on.</summary>
    [Parameter] public MediaType MediaType { get; set; }

    /// <summary>The genres of the provider for that kind, in the order to show them.</summary>
    [Parameter] public IReadOnlyList<ExternalGenreDto> Genres { get; set; } = [];

    /// <summary>The address of the Browse view filtered on one genre.</summary>
    public static string Href(MediaType mediaType, ExternalGenreDto genre) =>
        DiscoverBrowseRoutes.Href(new DiscoverBrowseQuery
        {
            MediaType = mediaType,
            GenreId = genre.Id,
            Sort = DiscoverBrowseRoutes.DefaultSort(mediaType)
        });

    private void Open(ExternalGenreDto genre) => Navigation.NavigateTo(Href(MediaType, genre));
}
