using System.Net;
using System.Reflection;
using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Shared.Dtos.Discovery;
using MediaType = K7.Server.Domain.Enums.MediaType;

namespace K7.Server.Infrastructure.MediaProcessing.MetadataProvider;

/// <summary>
/// Reads artists and albums at the metadata server Lidarr itself asks: a copy of MusicBrainz
/// that answers in a tenth of a second where MusicBrainz takes several, names everything by
/// the same identifiers, and gives an artist with everything it released in one call. It is
/// not ours and may be away: every method answers null when the server does not know, throws
/// when it fails, and the caller then asks MusicBrainz.
/// </summary>
public sealed class LidarrMetadataMirror
{
    private const string BaseUrl = "https://api.lidarr.audio/api/v0.4";
    private const string OfficialStatus = "Official";
    private const int ArtistSearchLimit = 6;
    private const int AlbumSearchLimit = 20;
    private const int ArtistAlbumsInSearch = 10;
    private const int MaxGenres = 5;
    private const int PictureParallelism = 6;

    private static readonly TimeSpan _restAfterFailure = TimeSpan.FromMinutes(5);
    private static readonly JsonSerializerOptions _options = new() { PropertyNameCaseInsensitive = true };
    private static long _restingUntilTicks;

    private readonly HttpClient _httpClient;
    private readonly TimeProvider _timeProvider;

    public LidarrMetadataMirror(HttpClient httpClient, TimeProvider timeProvider)
    {
        _httpClient = httpClient;
        _timeProvider = timeProvider;

        var version = Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "0.0.0";
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd($"K7/{version}");
        _httpClient.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    }

    /// <summary>False for a few minutes after a failure: a server that is away is not asked on every call.</summary>
    public bool IsAvailable => _timeProvider.GetUtcNow().UtcTicks >= Interlocked.Read(ref _restingUntilTicks);

    /// <summary>Artists first, then albums. An artist named exactly as the query brings its albums.</summary>
    public async Task<IReadOnlyList<ExternalTitle>> SearchAsync(string query, int coverSize, CancellationToken cancellationToken)
    {
        var escaped = Uri.EscapeDataString(query);
        var artistsTask = GetAsync<List<MirrorArtist>>($"search?type=artist&query={escaped}", cancellationToken);
        var albumsTask = GetAsync<List<MirrorAlbum>>($"search?type=album&query={escaped}", cancellationToken);
        var artists = await artistsTask ?? [];
        var albums = await albumsTask ?? [];

        var named = artists.FirstOrDefault(a => string.Equals(a.ArtistName, query, StringComparison.OrdinalIgnoreCase));
        IEnumerable<ExternalTitle> theirs = named is null
            ? []
            : ToReleases(named, coverSize).Where(r => r.ReleaseKind == MusicReleaseKinds.Album).Take(ArtistAlbumsInSearch);

        return
        [
            .. artists.Take(ArtistSearchLimit).Select(ToArtist).OfType<ExternalTitle>(),
            .. theirs
                .Concat(albums.Where(IsOfficial).Take(AlbumSearchLimit).Select(a => ToAlbum(a, coverSize)).OfType<ExternalTitle>())
                .DistinctBy(a => a.ExternalId)
        ];
    }

    public async Task<ExternalTitleDetails?> GetArtistAsync(string id, CancellationToken cancellationToken)
    {
        var artist = await GetAsync<MirrorArtist>($"artist/{Uri.EscapeDataString(id)}", cancellationToken);
        return artist is null || ToArtist(artist) is not { } title
            ? null
            : new ExternalTitleDetails(title, ReadGenres(artist.Genres), null, null, null, null, null);
    }

    /// <summary>The wide picture of an artist, the one that goes behind its page. Null when the server has none.</summary>
    public async Task<string?> GetArtistBackdropAsync(string id, CancellationToken cancellationToken)
    {
        var artist = await GetAsync<MirrorArtist>($"artist/{Uri.EscapeDataString(id)}", cancellationToken);
        return Image(artist?.Images, "Fanart");
    }

    /// <summary>
    /// The picture of each artist that has one, asked a few artists at a time. An artist the
    /// server does not know, or one call that fails, leaves that artist without a picture.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, string>> GetArtistPicturesAsync(
        IReadOnlyCollection<string> ids, CancellationToken cancellationToken)
    {
        var pictures = new System.Collections.Concurrent.ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        await Parallel.ForEachAsync(
            ids.Distinct(StringComparer.OrdinalIgnoreCase),
            new ParallelOptions { MaxDegreeOfParallelism = PictureParallelism, CancellationToken = cancellationToken },
            async (id, token) =>
            {
                if (!IsAvailable)
                    return;

                try
                {
                    var artist = await GetAsync<MirrorArtist>($"artist/{Uri.EscapeDataString(id)}", token);
                    if (Image(artist?.Images, "Poster") is { } picture)
                        pictures[id] = picture;
                }
                catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !token.IsCancellationRequested)
                {
                }
            });

        return pictures;
    }

    /// <summary>Null when the server does not know the artist.</summary>
    public async Task<IReadOnlyList<ExternalTitle>?> GetArtistReleasesAsync(string id, int coverSize, CancellationToken cancellationToken)
    {
        var artist = await GetAsync<MirrorArtist>($"artist/{Uri.EscapeDataString(id)}", cancellationToken);
        return artist is null ? null : ToReleases(artist, coverSize);
    }

    public async Task<ExternalTitleDetails?> GetAlbumAsync(string id, int coverSize, CancellationToken cancellationToken)
    {
        var album = await GetAsync<MirrorAlbum>($"album/{Uri.EscapeDataString(id)}", cancellationToken);
        return album is null || ToAlbum(album, coverSize) is not { } title
            ? null
            : new ExternalTitleDetails(title, ReadGenres(album.Genres), null, null, null, null, null, Tracks: ReadTracks(album));
    }

    internal static ExternalTitle? ToArtist(MirrorArtist artist)
    {
        if (string.IsNullOrWhiteSpace(artist.Id) || string.IsNullOrWhiteSpace(artist.ArtistName))
            return null;

        var about = !string.IsNullOrWhiteSpace(artist.Overview) ? artist.Overview : artist.Disambiguation;
        return new ExternalTitle(
            MediaType.MusicArtist,
            artist.Id,
            artist.ArtistName,
            null,
            Image(artist.Images, "Poster"),
            Image(artist.Images, "Fanart"),
            string.IsNullOrWhiteSpace(about) ? null : about,
            null);
    }

    /// <summary>What the artist released officially, latest first. The rest is bootlegs and promotional copies.</summary>
    internal static IReadOnlyList<ExternalTitle> ToReleases(MirrorArtist artist, int coverSize) =>
        (artist.Albums ?? [])
            .Where(a => !string.IsNullOrWhiteSpace(a.Id) && !string.IsNullOrWhiteSpace(a.Title))
            .Where(a => a.ReleaseStatuses?.Contains(OfficialStatus, StringComparer.OrdinalIgnoreCase) == true)
            .DistinctBy(a => a.Id)
            .Select(a =>
            {
                var date = MusicBrainzExternalCatalogProvider.ParseDate(a.ReleaseDate);
                return new ExternalTitle(
                    MediaType.MusicAlbum,
                    a.Id!,
                    a.Title!,
                    MusicBrainzExternalCatalogProvider.ParseYear(a.ReleaseDate),
                    MusicBrainzExternalCatalogProvider.Cover(a.Id!, coverSize),
                    null,
                    null,
                    null,
                    Subtitle: artist.ArtistName,
                    ReleaseKind: MusicBrainzExternalCatalogProvider.ToKind(a.Type, a.SecondaryTypes is { Count: > 0 }),
                    ParentExternalId: artist.Id,
                    ReleaseDate: date);
            })
            .OrderByDescending(r => r.ReleaseDate ?? (r.ReleaseYear is { } year ? new DateOnly(year, 1, 1) : DateOnly.MinValue))
            .ToList();

    internal static ExternalTitle? ToAlbum(MirrorAlbum album, int coverSize)
    {
        if (string.IsNullOrWhiteSpace(album.Id) || string.IsNullOrWhiteSpace(album.Title))
            return null;

        var artist = album.Artists?.FirstOrDefault(a => a.Id == album.ArtistId) ?? album.Artists?.FirstOrDefault();
        return new ExternalTitle(
            MediaType.MusicAlbum,
            album.Id,
            album.Title,
            MusicBrainzExternalCatalogProvider.ParseYear(album.ReleaseDate),
            SizedCover(Image(album.Images, "Cover"), coverSize),
            null,
            string.IsNullOrWhiteSpace(album.Overview) ? null : album.Overview,
            null,
            Subtitle: artist?.ArtistName,
            ReleaseKind: MusicBrainzExternalCatalogProvider.ToKind(album.Type, album.SecondaryTypes is { Count: > 0 }),
            ParentExternalId: album.ArtistId ?? artist?.Id,
            ReleaseDate: MusicBrainzExternalCatalogProvider.ParseDate(album.ReleaseDate));
    }

    /// <summary>The tracks of one official edition, the first the server lists, disc after disc.</summary>
    internal static IReadOnlyList<ExternalTrack> ReadTracks(MirrorAlbum album)
    {
        var releases = album.Releases ?? [];
        var release = releases.FirstOrDefault(r => string.Equals(r.Status, OfficialStatus, StringComparison.OrdinalIgnoreCase) && r.Tracks is { Count: > 0 })
            ?? releases.FirstOrDefault(r => r.Tracks is { Count: > 0 });

        return (release?.Tracks ?? [])
            .Where(t => !string.IsNullOrWhiteSpace(t.TrackName))
            .OrderBy(t => t.MediumNumber)
            .ThenBy(t => t.TrackPosition)
            .Select((t, index) => new ExternalTrack(index + 1, t.TrackName!, t.DurationMs is > 0 ? (int)(t.DurationMs.Value / 1000) : null))
            .ToList();
    }

    /// <summary>
    /// The archive serves a cover at 250, 500 and 1200 pixels from the same address: the size
    /// the server names is replaced by the one that is shown.
    /// </summary>
    internal static string? SizedCover(string? url, int size)
    {
        const string large = "-1200.jpg";
        return url is not null && url.EndsWith(large, StringComparison.OrdinalIgnoreCase)
            ? $"{url[..^large.Length]}-{(size > 250 ? 500 : 250)}.jpg"
            : url;
    }

    private static bool IsOfficial(MirrorAlbum album) =>
        album.ReleaseStatuses?.Contains(OfficialStatus, StringComparer.OrdinalIgnoreCase) == true;

    private static string? Image(List<MirrorImage>? images, string kind)
    {
        var url = images?.FirstOrDefault(i => string.Equals(i.CoverType, kind, StringComparison.OrdinalIgnoreCase))?.RemoteUrl;
        if (string.IsNullOrWhiteSpace(url))
            return null;

        return url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? $"https://{url[7..]}" : url;
    }

    private static List<string> ReadGenres(List<string>? genres) =>
        (genres ?? []).Where(g => !string.IsNullOrWhiteSpace(g)).Take(MaxGenres).ToList();

    private async Task<T?> GetAsync<T>(string pathAndQuery, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            using var response = await _httpClient.GetAsync(
                $"{BaseUrl}/{pathAndQuery}", HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest)
                return null;

            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            return await JsonSerializer.DeserializeAsync<T>(stream, _options, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            Interlocked.Exchange(ref _restingUntilTicks, (_timeProvider.GetUtcNow() + _restAfterFailure).UtcTicks);
            throw;
        }
    }

    internal sealed record MirrorImage(string? CoverType, string? RemoteUrl);

    internal sealed record MirrorArtist(
        string? Id,
        string? ArtistName,
        string? Disambiguation,
        string? Overview,
        List<string>? Genres,
        List<MirrorImage>? Images,
        List<MirrorArtistAlbum>? Albums);

    internal sealed record MirrorArtistAlbum(
        string? Id,
        string? Title,
        string? Type,
        List<string>? SecondaryTypes,
        List<string>? ReleaseStatuses,
        string? ReleaseDate);

    internal sealed record MirrorAlbum(
        string? Id,
        string? Title,
        string? Type,
        List<string>? SecondaryTypes,
        List<string>? ReleaseStatuses,
        string? ReleaseDate,
        string? ArtistId,
        string? Overview,
        List<string>? Genres,
        List<MirrorImage>? Images,
        List<MirrorArtist>? Artists,
        List<MirrorRelease>? Releases);

    internal sealed record MirrorRelease(string? Status, List<MirrorTrack>? Tracks);

    internal sealed record MirrorTrack(string? TrackName, int TrackPosition, int MediumNumber, long? DurationMs);
}
