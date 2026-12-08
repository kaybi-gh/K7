using System.Text.Json;
using System.Text.Json.Serialization;
using K7.Server.Application.Common.Extensions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Services;

namespace K7.Server.Infrastructure.MediaProcessing.MetadataProvider;

/// <summary>
/// Thirty seconds of each track of an album, from the public API of Deezer, which asks for no
/// key. Deezer knows nothing of the identifiers of MusicBrainz: the album is searched by the
/// names of its artist and its own, and only an album whose two names match is kept. Which
/// album of Deezer an album is does not change and is remembered; the addresses of the previews
/// are signed for a quarter of an hour and are read again on every call.
/// </summary>
internal sealed class DeezerPreviewProvider : IMusicPreviewProvider
{
    private const string BaseUrl = "https://api.deezer.com";
    private const int SearchLimit = 15;
    private const int TrackLimit = 100;
    private const long NoAlbum = 0;
    private const int NoDataCode = 800;

    private static readonly TimeSpan _foundDuration = TimeSpan.FromDays(1);
    private static readonly TimeSpan _missingDuration = TimeSpan.FromHours(1);
    private static readonly JsonSerializerOptions _options = new() { PropertyNameCaseInsensitive = true };

    private readonly HttpClient _httpClient;
    private readonly IBoundedMemoryCache _cache;

    public DeezerPreviewProvider(HttpClient httpClient, IBoundedMemoryCache cache)
    {
        _httpClient = httpClient;
        _cache = cache;

        ProviderHttp.Identify(_httpClient);
    }

    public string Name => "Deezer";

    public async Task<IReadOnlyList<MusicPreviewTrack>> GetAlbumTracksAsync(
        string artist, string album, int trackCount, CancellationToken cancellationToken = default)
    {
        var albumId = await FindAlbumAsync(artist, album, trackCount, cancellationToken);
        if (albumId == NoAlbum)
            return [];

        var tracks = await GetAsync<DeezerTrack>($"album/{albumId}/tracks?limit={TrackLimit}", cancellationToken);
        return tracks
            .Where(t => !string.IsNullOrWhiteSpace(t.Title) && IsPlayable(t.Preview))
            .Select(t => new MusicPreviewTrack(t.DiskNumber ?? 1, t.TrackPosition ?? 0, t.Title!, t.Preview!))
            .ToList();
    }

    /// <summary>
    /// The album to keep among what a search answered: same artist, and the same title or the
    /// title followed by the name of an edition ("Abbey Road (Remastered 2009)"). The exact
    /// title wins, then the edition whose number of tracks is the closest.
    /// </summary>
    internal static long ChooseAlbum(IEnumerable<DeezerAlbum> albums, string artist, string album, int trackCount)
    {
        var wantedArtist = MusicPreviewMatcher.Normalize(artist);
        var wantedAlbum = MusicPreviewMatcher.Normalize(album);
        if (wantedArtist.Length == 0 || wantedAlbum.Length == 0)
            return NoAlbum;

        return albums
            .Where(a => a.Id > 0 && MusicPreviewMatcher.Normalize(a.Artist?.Name) == wantedArtist)
            .Select(a => (Album: a, Title: MusicPreviewMatcher.Normalize(a.Title)))
            .Where(a => a.Title.StartsWith(wantedAlbum, StringComparison.Ordinal))
            .OrderBy(a => a.Title == wantedAlbum ? 0 : 1)
            .ThenBy(a => Math.Abs((a.Album.NbTracks ?? 0) - trackCount))
            .Select(a => a.Album.Id)
            .FirstOrDefault(NoAlbum);
    }

    // Only an address of the network of Deezer is handed to a browser.
    private static bool IsPlayable(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.Host.EndsWith(".dzcdn.net", StringComparison.OrdinalIgnoreCase);

    private async Task<long> FindAlbumAsync(string artist, string album, int trackCount, CancellationToken cancellationToken)
    {
        var cacheKey = $"deezer-album|{MusicPreviewMatcher.Normalize(artist)}|{MusicPreviewMatcher.Normalize(album)}|{trackCount}";
        if (_cache.TryGetValue(cacheKey, out var cached) && cached is long known)
            return known;

        // The search by field is exact but misses a name it spells another way: the plain
        // search then finds it, and the names are compared here either way.
        var found = await SearchAsync($"artist:\"{Clean(artist)}\" album:\"{Clean(album)}\"", artist, album, trackCount, cancellationToken);
        if (found == NoAlbum)
            found = await SearchAsync($"{artist} {album}", artist, album, trackCount, cancellationToken);

        _cache.SetWithSize(cacheKey, found, found == NoAlbum ? _missingDuration : _foundDuration);
        return found;
    }

    private async Task<long> SearchAsync(string query, string artist, string album, int trackCount, CancellationToken cancellationToken)
    {
        var albums = await GetAsync<DeezerAlbum>($"search/album?limit={SearchLimit}&q={Uri.EscapeDataString(query)}", cancellationToken);
        return ChooseAlbum(albums, artist, album, trackCount);
    }

    private static string Clean(string value) => value.Replace('"', ' ');

    private async Task<List<T>> GetAsync<T>(string pathAndQuery, CancellationToken cancellationToken)
    {
        var page = await ProviderHttp.WithDeadlineAsync(
            _httpClient,
            async token =>
            {
                using var response = await _httpClient.GetAsync($"{BaseUrl}/{pathAndQuery}", HttpCompletionOption.ResponseHeadersRead, token);
                response.EnsureSuccessStatusCode();
                await using var stream = await response.Content.ReadAsStreamAsync(token);
                return await JsonSerializer.DeserializeAsync<Page<T>>(stream, _options, token);
            },
            cancellationToken);

        // Deezer answers an error with a 200 and an error object in place of the data. "No
        // data" is an answer: there is nothing at this address. Any other (too many calls,
        // for one) is a failed call, not "nothing found": remembering it as an album Deezer
        // does not have would hide its previews for an hour.
        if (page?.Error is { ValueKind: JsonValueKind.Object } error
            && !(error.TryGetProperty("code", out var code) && code.ValueKind == JsonValueKind.Number && code.GetInt32() == NoDataCode))
        {
            throw new HttpRequestException("Deezer answered with an error.");
        }

        return page?.Data ?? [];
    }

    internal sealed record Page<T>(List<T>? Data, JsonElement? Error = null);

    internal sealed record DeezerArtist(string? Name);

    internal sealed record DeezerAlbum(
        long Id,
        string? Title,
        [property: JsonPropertyName("nb_tracks")] int? NbTracks,
        DeezerArtist? Artist);

    internal sealed record DeezerTrack(
        string? Title,
        string? Preview,
        [property: JsonPropertyName("track_position")] int? TrackPosition,
        [property: JsonPropertyName("disk_number")] int? DiskNumber);
}
