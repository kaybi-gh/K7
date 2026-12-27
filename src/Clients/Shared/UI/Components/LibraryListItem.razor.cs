using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Dtos.Entities.Medias;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Components;

/// <summary>A media as a line of a library or of a collection, with the look of the lines of a playlist.</summary>
public partial class LibraryListItem
{
    /// <summary>Height of the lines: a list of videos has wide pictures.</summary>
    public const float VideoHeight = 84;
    public const float MusicHeight = 64;

    private int? _rating;
    private int? _lastRating;
    private Guid? _lastId;
    private bool _pictureIsPoster;

    [Inject] private IK7ServerService ApiClient { get; set; } = default!;
    [Inject] private IStringLocalizer<SharedResource> S { get; set; } = default!;
    [Inject] private IUserRatingSync Ratings { get; set; } = default!;

    [Parameter, EditorRequired] public LiteMediaDto Item { get; set; } = default!;
    [Parameter] public string? Href { get; set; }
    [Parameter] public string? ElementId { get; set; }
    [Parameter] public EventCallback OnFocused { get; set; }
    [Parameter] public RenderFragment? Actions { get; set; }

    private bool IsMusic => LiteMediaThumbnailHelper.GetThumbShape(Item) is LiteMediaThumbnailHelper.ThumbShape.Square;

    private string RootClass =>
        $"library-list-item focusable {LiteMediaThumbnailHelper.GetShapeClass(LiteMediaThumbnailHelper.GetThumbShape(Item))}";

    private string? ThumbnailUrl { get; set; }

    private string PlaceholderIcon => IsMusic ? Phosphor.MusicNote : Phosphor.FilmSlate;

    private double? Duration => Item switch
    {
        LiteSerieEpisodeDto episode => episode.Duration,
        LiteMusicTrackDto track => track.Duration,
        _ => null
    };

    private string? SecondaryText
    {
        get
        {
            string?[] parts = Item switch
            {
                LiteSerieEpisodeDto episode => [episode.SerieTitle, $"S{episode.SeasonNumber} E{episode.EpisodeNumber}"],
                LiteSerieSeasonDto season => [season.SerieTitle, Year],
                LiteMusicTrackDto track => [track.ArtistName, track.AlbumTitle],
                LiteMusicAlbumDto album => [album.ArtistName, Year],
                _ => [Year]
            };
            var text = string.Join(", ", parts.Where(part => !string.IsNullOrWhiteSpace(part)));
            return text.Length > 0 ? text : null;
        }
    }

    private string? Year => Item.ReleaseDate?.Year.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private bool IsWatched => Item.UserState?.IsCompleted ?? false;
    private double Progress => Item.UserState?.ProgressPercentage ?? 0;

    protected override void OnParametersSet()
    {
        var picture = LiteMediaThumbnailHelper.ResolveRowPicture(Item);
        _pictureIsPoster = LiteMediaThumbnailHelper.GetThumbShape(Item) is LiteMediaThumbnailHelper.ThumbShape.Widescreen
            && picture?.Type is MetadataPictureType.Poster or MetadataPictureType.Cover && !IsMusic;
        ThumbnailUrl = ApiClient.GetAbsoluteUri(picture?.GetUri(MetadataPictureSize.Small)?.OriginalString)?.AbsoluteUri;

        if (Item.Id == _lastId && Item.UserRating == _lastRating)
            return;

        _lastId = Item.Id;
        _lastRating = Item.UserRating;
        _rating = Ratings.TryGet(Item.Id, out var rated) ? rated : Item.UserRating;
    }

    private void OnRatingChanged(int? rating) => _rating = rating;
}
