using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Mappings;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Dtos.Entities.PersonRoles;
using K7.Shared.Dtos.Entities.Persons;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Pages;

public partial class Person : IAsyncDisposable
{
    [Inject] private ThemeService ThemeService { get; set; } = default!;
    [Parameter]
    public required string Id { get; set; }

    private PersonDto? _person;
    private string? _portraitUrl;
    private string? _portraitColor;
    private string? _occupation;
    private PersonPageView? _view;
    private readonly List<PersonBackdropSlide> _backdrops = [];
    private readonly List<MediaCardViewModel> _medias = [];
    private readonly List<MediaCardViewModel> _discography = [];
    private List<MediaCardViewModel> _knownForCards = [];
    private Dictionary<string, PersonKnownForItemDto> _knownFor = [];
    private DiscoveryAvailabilityDto _discovery = new();
    private bool _wishesEnabled;
    private bool _loading = true;
    private int _activeBackdropIndex;
    private Timer? _backdropTimer;
    private bool _canTrackProgress;
    private bool _canExclude;
    private bool _canSetWatchState;
    private bool _isAdmin;
    private bool _isTv;

    // The rows picked in the settings of this kind of page.
    private bool Shows(MediaPageRows row) => SkinClasses.ShowsRow(ThemeService.Settings, MediaPageKind.Person, row);

    private bool HasDiscographyRow => _discography.Count > 0 && Shows(MediaPageRows.Discography);

    private bool HasFilmographyRow => _medias.Count > 0 && Shows(MediaPageRows.Filmography);

    private bool HasKnownForRow => _knownForCards.Count > 0 && Shows(MediaPageRows.KnownFor);

    private bool HasBelowContent => HasDiscographyRow || HasFilmographyRow || HasKnownForRow;

    // The view keeps the picture the slides go over, and is told of each slide (ApplyBackdrop).
    private string? FirstBackdropUrl => _backdrops.Count > 0 ? _backdrops[0].Url : null;

    private string? FirstBackdropHighResUrl =>
        _backdrops.Count > 0 ? _backdrops[0].HighResUrl : null;

    private string? FirstDominantColor => _backdrops.Count > 0 ? _backdrops[0].DominantColor : null;

    [Inject] private IK7DialogService DialogService { get; set; } = default!;

    [Inject] private IDiscoveryService DiscoveryService { get; set; } = default!;

    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    [Inject] private IFeatureAccessService FeatureAccess { get; set; } = default!;

    [Inject] private IUserAdminService UserAdminService { get; set; } = default!;

    [Inject] private K7HubClient K7HubClient { get; set; } = default!;

    [Inject] private ISpatialNavService SpatialNav { get; set; } = default!;

    protected override async Task OnInitializedAsync()
    {
        K7HubClient.PersonPicturesUpdated += OnPersonPicturesUpdated;
        _isTv = await DeviceService.GetDeviceTypeAsync() == DeviceType.TV;

        _canTrackProgress = await FeatureAccess.HasCapabilityAsync(Capability.CanResumePlayback);
        (_canExclude, _isAdmin) = await MediaCardExcludeActions.LoadPermissionsAsync(FeatureAccess);
        _canSetWatchState = await WatchStateActions.CanSetWatchStateAsync(FeatureAccess);

        _person = await k7ServerService.GetPersonAsync(Guid.Parse(Id));
        if (_person is null)
        {
            _loading = false;
            return;
        }

        ApplyPortraitUrl(_person);
        _occupation = FormatOccupation(_person);

        var seenMedia = new HashSet<Guid>();
        var seenSeries = new HashSet<Guid>();

        foreach (var role in _person.Roles)
        {
            if (seenMedia.Add(role.MediaId) && _backdrops.Count < 5)
            {
                var backdropPicture = role.Media?.Pictures
                    ?.FirstOrDefault(p => p.Type == MetadataPictureType.Backdrop);
                var (url, highResUrl) = MetadataPictureDisplayHelper.ResolveAdaptiveBackdropUrls(
                    backdropPicture,
                    apiClient);
                if (url is not null)
                    _backdrops.Add(new PersonBackdropSlide(url, highResUrl, backdropPicture?.DominantColor));
            }

            AddFilmographyRole(role, seenSeries);
        }

        var seenAlbums = new HashSet<Guid>();
        var seenAlbumTitles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var role in _person.Roles)
        {
            // Albums directly linked via PersonRole (e.g. MusicTrack roles)
            if (role.Media is LiteMusicAlbumDto album
                && seenAlbums.Add(album.Id)
                && (album.Title is null || seenAlbumTitles.Add(album.Title)))
            {
                AddAlbumToDiscography(album);
            }

            // Albums from MusicArtist (via MusicArtistMember role)
            if (role.Media is LiteMusicArtistDto artist)
            {
                if (artist.Albums is { } albums)
                {
                    foreach (var artistAlbum in albums)
                    {
                        if (seenAlbums.Add(artistAlbum.Id)
                            && (artistAlbum.Title is null || seenAlbumTitles.Add(artistAlbum.Title)))
                        {
                            AddAlbumToDiscography(artistAlbum);
                        }
                    }
                }

                // Albums where this artist appears as a guest (featuring)
                if (artist.GuestAppearanceAlbums is { } guestAlbums)
                {
                    foreach (var guestAlbum in guestAlbums)
                    {
                        if (seenAlbums.Add(guestAlbum.Id)
                            && (guestAlbum.Title is null || seenAlbumTitles.Add(guestAlbum.Title)))
                        {
                            AddAlbumToDiscography(guestAlbum);
                        }
                    }
                }
            }
        }

        _discography.Sort((a, b) => string.Compare(b.AdditionalInformations, a.AdditionalInformations, StringComparison.Ordinal));

        if (_backdrops.Count > 1)
        {
            _backdropTimer = new Timer(_ =>
            {
                _activeBackdropIndex = (_activeBackdropIndex + 1) % _backdrops.Count;
                var slide = _backdrops[_activeBackdropIndex];
                InvokeAsync(() => _view?.ApplyBackdrop(slide.Url, slide.DominantColor, soft: true)).FireAndForget();
            }, null, TimeSpan.FromSeconds(6), TimeSpan.FromSeconds(6));
        }

        _loading = false;

        LoadKnownForAsync().FireAndForget();
    }

    // One sentence: "Actor, director". In French the words follow the gender the catalog knows,
    // and are neutral ones when it knows none.
    private string? FormatOccupation(PersonDto person)
    {
        var form = person.Gender is PersonGender.Male or PersonGender.Female ? person.Gender.ToString() : "Neutral";
        var names = string.Join(", ", PersonOccupations.Of(person.Roles).Select(occupation => L[$"Occupation{occupation}_{form}"].Value));
        return names.Length == 0 ? null : char.ToUpper(names[0]) + names[1..];
    }

    private async Task LoadKnownForAsync()
    {
        if (_person is null) return;

        try
        {
            var knownFor = await k7ServerService.GetPersonKnownForAsync(_person.Id);
            if (knownFor.Count > 0)
                await LoadDiscoveryAvailabilityAsync();

            // A movie and a show can share a number at the provider: the kind is part of the key.
            _knownFor = knownFor
                .DistinctBy(KnownForKey)
                .ToDictionary(KnownForKey);
            _knownForCards = _knownFor
                .Select(entry => new MediaCardViewModel
                {
                    Id = entry.Key,
                    Title = entry.Value.Title,
                    PictureUrl = entry.Value.PosterUrl,
                    AdditionalInformations = entry.Value.Year?.ToString()
                })
                .ToList();
            await InvokeAsync(StateHasChanged);
        }
        catch
        {
            // Non-critical
        }
    }

    // The page of a title the server does not have opens while Discover of its kind is on for
    // the account. Otherwise the card stays a plain poster. Wishes are a kind of collection:
    // the menu of a card follows the right to keep collections.
    private async Task LoadDiscoveryAvailabilityAsync()
    {
        _wishesEnabled = await FeatureAccess.HasCapabilityAsync(Capability.CanCreatePlaylist);
        try
        {
            _discovery = await DiscoveryService.GetDiscoveryAvailabilityAsync();
        }
        catch (HttpRequestException)
        {
            _discovery = new DiscoveryAvailabilityDto();
        }
    }

    private static string KnownForKey(PersonKnownForItemDto item) =>
        $"{ExternalTitleRoutes.ToKind(KnownForMediaType(item))}-{item.ExternalId}";

    private static MediaType KnownForMediaType(PersonKnownForItemDto item) =>
        PersonKnownForMediaTypes.IsShow(item.MediaType) ? MediaType.Serie : MediaType.Movie;

    private void AddFilmographyRole(PersonRoleDto role, HashSet<Guid> seenSeries)
    {
        switch (role.Media)
        {
            case LiteMovieDto movie when _medias.All(m => m.Id != movie.Id.ToString()):
                if (movie.ToCardViewModel(apiClient, FormatSeasonNumber) is { } movieCard)
                    _medias.Add(movieCard);
                break;

            case LiteSerieDto serie when seenSeries.Add(serie.Id):
                if (serie.ToCardViewModel(apiClient, FormatSeasonNumber) is { } serieCard)
                    _medias.Add(serieCard);
                break;

            case LiteSerieEpisodeDto episode when seenSeries.Add(episode.SerieId):
                var serieMedia = _person!.Roles
                    .Select(r => r.Media)
                    .OfType<LiteSerieDto>()
                    .FirstOrDefault(s => s.Id == episode.SerieId);

                if (serieMedia?.ToCardViewModel(apiClient, FormatSeasonNumber) is { } serieFromRole)
                {
                    _medias.Add(serieFromRole);
                    break;
                }

                if (ToSerieCardFromEpisode(episode) is { } serieFromEpisode)
                    _medias.Add(serieFromEpisode);
                break;
        }
    }

    private MediaCardViewModel? ToSerieCardFromEpisode(LiteSerieEpisodeDto episode)
    {
        if (episode.ToCardViewModel(apiClient, FormatSeasonNumber, useParentTitle: true) is not { } card)
            return null;

        var seriePoster = episode.SeriePictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Poster)
            ?? episode.SeriePictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Cover)
            ?? episode.SeriePictures?.FirstOrDefault();

        var posterUrl = seriePoster is not null
            ? apiClient.GetAbsoluteUri(seriePoster.GetUri(MetadataPictureSize.Medium)?.OriginalString)?.AbsoluteUri
            : card.PictureUrl;

        return card with
        {
            Id = episode.SerieId.ToString(),
            Kind = MediaCardKind.Serie,
            MediaType = MediaType.Serie,
            Title = episode.SerieTitle ?? card.Title,
            TitleHref = null,
            AdditionalInformations = episode.SerieReleaseDate?.Year.ToString(),
            PictureUrl = posterUrl,
            ParentId = null,
            SeasonNumber = null,
            EpisodeNumber = null
        };
    }

    private string FormatSeasonNumber(int seasonNumber) => string.Format(S["SeasonNumber"], seasonNumber);

    private static string GetFilmographyHref(MediaCardViewModel item) => item.Kind switch
    {
        MediaCardKind.Serie => $"/series/{item.Id}",
        _ => $"/movies/{item.Id}"
    };

    private static MediaCardVariant GetFilmographyVariant(MediaCardViewModel item) =>
        item.Kind == MediaCardKind.Cover ? MediaCardVariant.Cover : MediaCardVariant.Poster;

    private async Task ExcludeForSelf(MediaCardViewModel item)
    {
        if (await MediaCardExcludeActions.ExcludeForSelfAsync(item, UserAdminService, Snackbar, S))
            _medias.RemoveAll(m => m.Id == item.Id || m.ParentId == item.Id);
    }

    private void AddAlbumToDiscography(LiteMusicAlbumDto album)
    {
        var coverUri = album.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Cover)
            ?? album.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Poster);

        if (_backdrops.Count < 5
            && apiClient.GetAbsoluteUri(
                coverUri?.GetUri(MetadataPictureDisplayHelper.SizeForHeroBackdrop())?.OriginalString)?.AbsoluteUri is { } coverUrl)
        {
            _backdrops.Add(new PersonBackdropSlide(coverUrl, null, coverUri?.DominantColor));
        }

        _discography.Add(new MediaCardViewModel
        {
            Id = album.Id.ToString(),
            Kind = MediaCardKind.Cover,
            MediaType = MediaType.MusicAlbum,
            UserRating = album.UserRating,
            Title = album.Title,
            AdditionalInformations = album.ReleaseDate?.Year.ToString(),
            PictureUrl = apiClient.GetAbsoluteUri(
                coverUri?.GetUri(MetadataPictureSize.Medium)?.OriginalString)?.AbsoluteUri
        });
    }

    private void ApplyPortraitUrl(PersonDto person, DateTimeOffset? cacheVersion = null)
    {
        var portrait = PersonRoleDisplayHelper.ResolvePortrait(person);
        _portraitColor = portrait?.DominantColor;
        var portraitUri = apiClient.GetAbsoluteUri(
            portrait?.GetUri(MetadataPictureSize.Medium)?.OriginalString)?.AbsoluteUri;
        _portraitUrl = MediaPictureUrlHelper.WithCacheBuster(portraitUri, cacheVersion);
    }

    private void OnPersonPicturesUpdated(Guid personId)
    {
        if (_person is null || _person.Id != personId)
            return;

        InvokeAsync(ReloadPortraitAsync).FireAndForget();
    }

    private async Task ReloadPortraitAsync()
    {
        if (!Guid.TryParse(Id, out var personId))
            return;

        var person = await k7ServerService.GetPersonAsync(personId);
        if (person is null)
            return;

        _person = person;
        ApplyPortraitUrl(person, DateTimeOffset.UtcNow);
        StateHasChanged();
    }

    private async Task RefreshMetadataAsync()
    {
        if (_person is null) return;
        try
        {
            await k7ServerService.RefreshPersonMetadataAsync(_person.Id);
            Snackbar.Add(L["RefreshMetadataSent"], K7Severity.Success);
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
    }

    private async Task OpenEditMetadataDialogAsync()
    {
        if (_person is null) return;

        var parameters = new K7DialogParameters<EditMetadataDialog>
        {
            { x => x.Person, _person }
        };

        var options = new K7DialogOptions { CloseOnEscapeKey = true, MaxWidth = K7DialogMaxWidth.Large, FullWidth = true };
        var dialog = await DialogService.ShowAsync<EditMetadataDialog>(L["EditMetadata"], parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false })
        {
            _person = await k7ServerService.GetPersonAsync(Guid.Parse(Id));
            if (_person is not null)
                ApplyPortraitUrl(_person, DateTimeOffset.UtcNow);
        }
    }

    public ValueTask DisposeAsync()
    {
        K7HubClient.PersonPicturesUpdated -= OnPersonPicturesUpdated;
        _backdropTimer?.Dispose();
        return ValueTask.CompletedTask;
    }

    private readonly record struct PersonBackdropSlide(string Url, string? HighResUrl, string? DominantColor);
}
