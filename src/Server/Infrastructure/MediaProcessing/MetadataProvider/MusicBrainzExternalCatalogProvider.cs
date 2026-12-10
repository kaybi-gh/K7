using System.Globalization;
using System.Net;
using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Services;
using K7.Shared.Dtos.Discovery;
using Microsoft.Extensions.Logging;
using MediaType = K7.Server.Domain.Enums.MediaType;

namespace K7.Server.Infrastructure.MediaProcessing.MetadataProvider;

/// <summary>
/// Reads artists and albums for the features that show music the server does not have.
/// MusicBrainz names everything and lists what an artist released; the metadata server of
/// Lidarr holds a copy of it that answers much faster, so a search, an artist and an album
/// are asked there first and at MusicBrainz when it has no answer. ListenBrainz says what is
/// listened to, what just came out and which artists go together; Wikidata gives the picture
/// of an artist, asked for many artists in one call; the Cover Art Archive serves the cover
/// of an album. None needs a key.
/// </summary>
internal sealed class MusicBrainzExternalCatalogProvider : IExternalMusicCatalogProvider
{
    private const string MusicBrainzUrl = "https://musicbrainz.org/ws/2";
    private const string MusicBrainzHost = "musicbrainz.org";
    private const string ListenBrainzUrl = "https://api.listenbrainz.org/1";
    private const string ListenBrainzLabsUrl = "https://labs.api.listenbrainz.org";
    private const string CoverArtUrl = "https://coverartarchive.org";
    private const string ArchiveUrl = "https://archive.org/download";
    private const string VariousArtistsId = "89ad4ac3-39f7-470e-963a-56509c546377";
    private const string WikidataSparqlUrl = "https://query.wikidata.org/sparql";
    private const string WikidataQueryHost = "query.wikidata.org";

    // What the Browse view leaves out: release groups that hold another release of songs out
    // elsewhere, or no music. A soundtrack stays, it has a genre of its own.
    private const string BrowseExcludedTypes = "compilation OR live OR remix OR \"dj-mix\" OR demo OR interview OR spokenword OR audiobook";

    // The data set ListenBrainz builds its similar artists from. It names it in the address.
    private const string SimilarArtistsAlgorithm =
        "session_based_days_7500_session_300_contribution_5_threshold_10_limit_100_filter_True_skip_30";

    private const int ArtistSearchLimit = 6;
    private const int AlbumSearchLimit = 20;
    private const int MinSearchScore = 50;
    private const int ReleasePageSize = 100;
    private const int MaxReleasePages = 4;
    private const int TrendingArtistCount = 40;
    private const int TrendingAlbumCount = 80;
    private const int PopularArtistCount = 1000;
    private const int SimilarArtistCount = 30;
    private const int BrowsePageSize = 100;
    private const int ImageBatchSize = 50;
    private const int MaxNameLookups = 200;
    private const int ListCoverSize = 250;
    private const int PageCoverSize = 500;
    private const int ArtistImageWidth = 500;

    private static readonly TimeSpan _retryDelay = TimeSpan.FromSeconds(2);
    private static readonly JsonSerializerOptions _freshOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private readonly HttpClient _httpClient;
    private readonly LidarrMetadataMirror _mirror;
    private readonly OutboundRateLimiter _rateLimiter;
    private readonly ILogger<MusicBrainzExternalCatalogProvider> _logger;

    public MusicBrainzExternalCatalogProvider(
        HttpClient httpClient,
        LidarrMetadataMirror mirror,
        OutboundRateLimiter rateLimiter,
        ILogger<MusicBrainzExternalCatalogProvider> logger)
    {
        _httpClient = httpClient;
        _mirror = mirror;
        _rateLimiter = rateLimiter;
        _logger = logger;

        ProviderHttp.Identify(_httpClient);
    }

    public string ProviderName => "musicbrainz";

    public Task<ExternalTitleDetails?> GetDetailsAsync(
        MediaType mediaType, string externalId, CancellationToken cancellationToken = default) => mediaType switch
        {
            MediaType.MusicArtist => GetArtistAsync(externalId, cancellationToken),
            MediaType.MusicAlbum => GetAlbumAsync(externalId, cancellationToken),
            _ => Task.FromResult<ExternalTitleDetails?>(null)
        };

    public async Task<IReadOnlyList<ExternalTitle>> SearchAsync(string query, CancellationToken cancellationToken = default)
    {
        var terms = EscapeLucene(query);
        if (terms.Length == 0)
            return [];

        var mirrored = await FromMirrorAsync(
            "search", async () => await _mirror.SearchAsync(query.Trim(), ListCoverSize, cancellationToken), cancellationToken);
        // An artist the copy has no picture of keeps its placeholder: asking Wikidata for it
        // can take longer than the search itself.
        if (mirrored is { Count: > 0 })
            return await WithReadableNamesAsync(mirrored, cancellationToken);

        // The two searches are sent a second apart, as MusicBrainz asks, without the second
        // waiting for the answer to the first.
        var artistsTask = SearchArtistsAsync(terms, cancellationToken);
        var albumsTask = SearchAlbumsAsync(terms, cancellationToken);
        return await WithReadableNamesAsync([.. await artistsTask, .. await albumsTask], cancellationToken);
    }

    public async Task<IReadOnlyList<ExternalTitle>> GetArtistReleasesAsync(
        string artistExternalId, CancellationToken cancellationToken = default)
    {
        var mirrored = await FromMirrorAsync(
            "releases",
            () => _mirror.GetArtistReleasesAsync(artistExternalId, ListCoverSize, cancellationToken),
            cancellationToken);
        if (mirrored is not null)
            return await WithReadableNamesAsync(mirrored, cancellationToken);

        var releases = new List<ExternalTitle>();
        for (var page = 0; page < MaxReleasePages; page++)
        {
            // Release groups that only hold bootlegs or promotional releases are left out, as on the site.
            using var found = await GetMusicBrainzAsync(
                $"release-group?artist={Uri.EscapeDataString(artistExternalId)}&inc=artist-credits&release-group-status=website-default"
                + $"&limit={ReleasePageSize}&offset={page * ReleasePageSize}",
                cancellationToken);
            if (found is null)
                break;

            var count = 0;
            foreach (var group in Items(found.RootElement, "release-groups"))
            {
                count++;
                if (ReadReleaseGroup(group, artistExternalId, null) is { } album)
                    releases.Add(album);
            }

            if (count < ReleasePageSize || (page + 1) * ReleasePageSize >= ReadInt(found.RootElement, "release-group-count"))
                break;
        }

        var ordered = releases
            .DistinctBy(r => r.ExternalId)
            .OrderByDescending(r => r.ReleaseDate ?? (r.ReleaseYear is { } year ? new DateOnly(year, 1, 1) : DateOnly.MinValue))
            .ToList();
        return await WithReadableNamesAsync(ordered, cancellationToken);
    }

    public async Task<IReadOnlyList<ExternalTitle>> GetTrendingArtistsAsync(CancellationToken cancellationToken = default)
    {
        using var found = await GetAsync(
            $"{ListenBrainzUrl}/stats/sitewide/artists?range=week&count={TrendingArtistCount}", cancellationToken);
        var artists = new List<ExternalTitle>();
        foreach (var artist in Items(Property(found?.RootElement, "payload"), "artists"))
        {
            if (ReadString(artist, "artist_mbid") is { } id && ReadString(artist, "artist_name") is { } name)
                artists.Add(Artist(id, name, null));
        }

        var named = await WithReadableNamesAsync(artists.DistinctBy(a => a.ExternalId).ToList(), cancellationToken);
        return await WithImagesAsync(named, cancellationToken);
    }

    public async Task<IReadOnlyList<ExternalTitle>> GetTrendingAlbumsAsync(CancellationToken cancellationToken = default)
    {
        using var found = await GetAsync(
            $"{ListenBrainzUrl}/stats/sitewide/release-groups?range=week&count={TrendingAlbumCount}", cancellationToken);
        var albums = new List<ExternalTitle>();
        foreach (var group in Items(Property(found?.RootElement, "payload"), "release_groups"))
        {
            if (ReadString(group, "release_group_mbid") is not { } id || ReadString(group, "release_group_name") is not { } title)
                continue;

            albums.Add(new ExternalTitle(
                MediaType.MusicAlbum,
                id,
                title,
                null,
                Cover(ReadString(group, "caa_release_mbid"), ReadLong(group, "caa_id"), ListCoverSize),
                null,
                null,
                null,
                Subtitle: ReadString(group, "artist_name"),
                ParentExternalId: FirstString(group, "artist_mbids")));
        }

        // The list repeats an album once per edition listened to.
        return await WithReadableNamesAsync(albums.DistinctBy(a => a.ExternalId).ToList(), cancellationToken);
    }

    public async Task<IReadOnlyList<ExternalTitle>> GetPopularArtistsAsync(CancellationToken cancellationToken = default)
    {
        using var found = await GetAsync(
            $"{ListenBrainzUrl}/stats/sitewide/artists?range=month&count={PopularArtistCount}", cancellationToken);
        var artists = new List<ExternalTitle>();
        foreach (var artist in Items(Property(found?.RootElement, "payload"), "artists"))
        {
            // "Various Artists" is listened to a lot and is nobody.
            if (ReadString(artist, "artist_mbid") is { } id && id != VariousArtistsId && ReadString(artist, "artist_name") is { } name)
                artists.Add(Artist(id, name, null));
        }

        return await WithReadableNamesAsync(artists.DistinctBy(a => a.ExternalId).ToList(), cancellationToken);
    }

    public async Task<IReadOnlyList<ExternalTitle>> GetFreshReleasesAsync(int days, CancellationToken cancellationToken = default)
    {
        var address = $"{ListenBrainzUrl}/explore/fresh-releases/?days={days.ToString(CultureInfo.InvariantCulture)}"
            + "&past=true&future=false&sort=release_date";
        // The answer lists every release of the period, several megabytes of them: it is read as
        // it comes. It does not say what is listened to (its count of listens is always zero),
        // so everything is kept, latest first, and the caller picks the artists it wants.
        var payload = await ProviderHttp.WithDeadlineAsync(
            _httpClient,
            async token =>
            {
                using var response = await _httpClient.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, token);
                response.EnsureSuccessStatusCode();
                if (response.StatusCode == HttpStatusCode.NoContent)
                    return null;

                EnsureJson(response);
                await using var stream = await response.Content.ReadAsStreamAsync(token);
                return await JsonSerializer.DeserializeAsync<FreshReleasesAnswer>(stream, _freshOptions, token);
            },
            cancellationToken);

        return (payload?.Payload?.Releases ?? [])
            .Where(r => !string.IsNullOrEmpty(r.ReleaseGroupMbid) && !string.IsNullOrEmpty(r.ReleaseName))
            .GroupBy(r => r.ReleaseGroupMbid!)
            .Select(g => g.FirstOrDefault(r => r.CaaId is not null) ?? g.First())
            .OrderByDescending(r => r.ReleaseDate, StringComparer.Ordinal)
            .Select(r =>
            {
                var date = ParseDate(r.ReleaseDate);
                return new ExternalTitle(
                    MediaType.MusicAlbum,
                    r.ReleaseGroupMbid!,
                    r.ReleaseName!,
                    date?.Year,
                    Cover(r.CaaReleaseMbid, r.CaaId, ListCoverSize),
                    null,
                    null,
                    null,
                    Subtitle: r.ArtistCreditName,
                    ReleaseKind: ToKind(r.ReleaseGroupPrimaryType, r.ReleaseGroupSecondaryType is { Length: > 0 }),
                    ParentExternalId: r.ArtistMbids?.FirstOrDefault(),
                    ReleaseDate: date);
            })
            .ToList();
    }

    public async Task<IReadOnlyList<ExternalTitle>> GetSimilarArtistsAsync(
        string artistExternalId, CancellationToken cancellationToken = default)
    {
        using var found = await GetAsync(
            $"{ListenBrainzLabsUrl}/similar-artists/json?artist_mbids={Uri.EscapeDataString(artistExternalId)}&algorithm={SimilarArtistsAlgorithm}",
            cancellationToken);
        var artists = new List<ExternalTitle>();
        if (found?.RootElement is { ValueKind: JsonValueKind.Array } rows)
        {
            foreach (var row in rows.EnumerateArray())
            {
                if (ReadString(row, "artist_mbid") is { } id && ReadString(row, "name") is { } name)
                    artists.Add(Artist(id, name, ReadString(row, "comment")));
            }
        }

        var named = await WithReadableNamesAsync(
            artists.Where(a => a.ExternalId != artistExternalId).DistinctBy(a => a.ExternalId).Take(SimilarArtistCount).ToList(),
            cancellationToken);
        return await WithImagesAsync(named, cancellationToken);
    }

    /// <summary>
    /// One search of release groups per page: the Lucene query of <see cref="BrowseQuery"/>,
    /// a hundred at a time. The copy of MusicBrainz has no search by genre, so MusicBrainz is
    /// asked, in the lane of the pages. The cover of each album is the address of the archive
    /// by release group, which costs no call here.
    /// </summary>
    public async Task<ExternalTitlePage> BrowseAlbumsAsync(ExternalBrowseRequest request, CancellationToken cancellationToken = default)
    {
        var offset = (Math.Max(1, request.Page) - 1) * BrowsePageSize;
        using var found = await GetMusicBrainzAsync(
            $"release-group?query={Uri.EscapeDataString(BrowseQuery(request))}"
            + $"&limit={BrowsePageSize.ToString(CultureInfo.InvariantCulture)}&offset={offset.ToString(CultureInfo.InvariantCulture)}",
            cancellationToken);
        if (found is null)
            return ExternalTitlePage.Empty;

        var count = 0;
        var albums = new List<ExternalTitle>();
        foreach (var group in Items(found.RootElement, "release-groups"))
        {
            count++;
            if (ReadReleaseGroup(group, null, null) is { } album)
                albums.Add(album);
        }

        var hasMore = count > 0 && offset + count < ReadInt(found.RootElement, "count");
        return new ExternalTitlePage(
            await WithReadableNamesAsync(albums.DistinctBy(a => a.ExternalId).ToList(), cancellationToken), hasMore);
    }

    /// <summary>
    /// The search of the Browse view: the kind asked for, or the three a request can take; the
    /// genre as a tag; the decade as a range of first release dates. Dates are compared as
    /// text, so the range ends on the last day of the decade to keep a date with a month and a day.
    /// </summary>
    internal static string BrowseQuery(ExternalBrowseRequest request)
    {
        var kinds = request.ReleaseKind is { Length: > 0 } kind
            ? kind.ToLowerInvariant()
            : string.Join(" OR ", MusicReleaseKinds.Requestable.Select(k => k.ToLowerInvariant()));
        var parts = new List<string> { $"primarytype:({kinds})" };
        // A tag of several words is one phrase. The genres come from a fixed list: a quote in
        // one would only end the phrase early, it is dropped all the same.
        if (request.GenreId?.Replace("\"", string.Empty, StringComparison.Ordinal).Trim() is { Length: > 0 } tag)
            parts.Add($"tag:\"{tag}\"");
        if (request.Decade is { } decade)
        {
            var first = decade.ToString(CultureInfo.InvariantCulture);
            var last = (decade + 9).ToString(CultureInfo.InvariantCulture);
            parts.Add($"firstreleasedate:[{first} TO {last}-12-31]");
        }

        return $"{string.Join(" AND ", parts)} AND NOT secondarytype:({BrowseExcludedTypes})";
    }

    /// <summary>Album, EP or single when the release is nothing else; anything with a second type is "other".</summary>
    internal static string ToKind(string? primaryType, bool hasSecondaryTypes)
    {
        if (hasSecondaryTypes)
            return MusicReleaseKinds.Other;

        return primaryType?.ToLowerInvariant() switch
        {
            "album" => MusicReleaseKinds.Album,
            "ep" => MusicReleaseKinds.Ep,
            "single" => MusicReleaseKinds.Single,
            _ => MusicReleaseKinds.Other
        };
    }

    /// <summary>A full day only: a year or a month alone gives no date.</summary>
    internal static DateOnly? ParseDate(string? date) =>
        DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed
            : null;

    internal static int? ParseYear(string? date) =>
        date is { Length: >= 4 } && int.TryParse(date.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var year) && year > 0
            ? year
            : null;

    /// <summary>
    /// The words of a query, without what the search syntax of MusicBrainz reads as an operator:
    /// its signs, and the words AND, OR and NOT, which are words like the others in lower case.
    /// </summary>
    internal static string EscapeLucene(string query)
    {
        var cleaned = new string(query.Select(c => char.IsLetterOrDigit(c) || c is '\'' or '.' ? c : ' ').ToArray());
        return string.Join(
            ' ',
            cleaned
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(word => word is "AND" or "OR" or "NOT" ? word.ToLowerInvariant() : word));
    }

    /// <summary>
    /// The address of a cover the archive is known to have, read without the two redirections
    /// its address by album goes through. Null when ListenBrainz knows no cover: the card then
    /// shows its placeholder at once instead of waiting for an answer that says "none".
    /// </summary>
    internal static string? Cover(string? releaseId, long? coverId, int size) =>
        string.IsNullOrEmpty(releaseId) || coverId is null
            ? null
            : $"{ArchiveUrl}/mbid-{releaseId}/mbid-{releaseId}-{coverId.Value.ToString(CultureInfo.InvariantCulture)}_thumb{size.ToString(CultureInfo.InvariantCulture)}.jpg";

    // The archive answers this address with the front cover of the album, or with nothing.
    internal static string Cover(string releaseGroupId, int size) =>
        $"{CoverArtUrl}/release-group/{releaseGroupId}/front-{size.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>
    /// A release group as MusicBrainz lists it. The artist comes from the credit of the release,
    /// or from <paramref name="artistId"/> when the list is the one of an artist.
    /// </summary>
    internal static ExternalTitle? ReadReleaseGroup(JsonElement group, string? artistId, int? coverSize)
    {
        if (ReadString(group, "id") is not { } id || ReadString(group, "title") is not { Length: > 0 } title)
            return null;

        var credits = Items(group, "artist-credit").ToList();
        var artistName = string.Concat(credits.Select(c => $"{ReadString(c, "name")}{ReadString(c, "joinphrase")}")).Trim();
        var firstArtistId = credits.Select(c => ReadString(Property(c, "artist"), "id")).FirstOrDefault(v => v is not null);
        var date = ReadString(group, "first-release-date");

        return new ExternalTitle(
            MediaType.MusicAlbum,
            id,
            title,
            ParseYear(date),
            Cover(id, coverSize ?? ListCoverSize),
            null,
            null,
            null,
            Subtitle: artistName.Length > 0 ? artistName : null,
            ReleaseKind: ToKind(ReadString(group, "primary-type"), Items(group, "secondary-types").Any()),
            ParentExternalId: artistId ?? firstArtistId,
            ReleaseDate: ParseDate(date));
    }

    private async Task<IReadOnlyList<ExternalTitle>> SearchArtistsAsync(string terms, CancellationToken cancellationToken)
    {
        var artists = new List<ExternalTitle>();
        using (var found = await GetMusicBrainzAsync(
            $"artist?query={Uri.EscapeDataString(terms)}&limit={ArtistSearchLimit}", cancellationToken))
        {
            foreach (var artist in Items(found?.RootElement, "artists"))
            {
                if (ReadInt(artist, "score") >= MinSearchScore && ReadString(artist, "id") is { } id && ReadString(artist, "name") is { } name)
                    artists.Add(Artist(id, name, ReadString(artist, "disambiguation")));
            }
        }

        return await WithImagesAsync(artists, cancellationToken);
    }

    private async Task<IReadOnlyList<ExternalTitle>> SearchAlbumsAsync(string terms, CancellationToken cancellationToken)
    {
        var albums = new List<ExternalTitle>();
        var albumQuery = $"releasegroup:({terms}) OR artist:({terms})";
        using var found = await GetMusicBrainzAsync(
            $"release-group?query={Uri.EscapeDataString(albumQuery)}&limit={AlbumSearchLimit}", cancellationToken);
        foreach (var group in Items(found?.RootElement, "release-groups"))
        {
            if (ReadInt(group, "score") >= MinSearchScore && ReadReleaseGroup(group, null, null) is { } album)
                albums.Add(album);
        }

        return albums;
    }

    /// <summary>
    /// What the copy of MusicBrainz answers, or null when it does not know or cannot be
    /// reached: MusicBrainz is then asked, as if the copy was not there.
    /// </summary>
    private async Task<T?> FromMirrorAsync<T>(string what, Func<Task<T?>> read, CancellationToken cancellationToken)
        where T : class
    {
        if (!_mirror.IsAvailable)
            return null;

        try
        {
            return await read();
        }
        catch (Exception ex) when (ProviderHttp.IsFailure(ex, cancellationToken))
        {
            _logger.LogInformation(ex, "The copy of MusicBrainz did not answer for {What}: MusicBrainz is asked instead", what);
            return null;
        }
    }

    // The artists the copy has no picture for get the one Wikidata has.
    private async Task<IReadOnlyList<ExternalTitle>> WithMissingImagesAsync(
        IReadOnlyList<ExternalTitle> titles, CancellationToken cancellationToken)
    {
        var missing = titles.Where(t => t.MediaType == MediaType.MusicArtist && t.PosterUrl is null).ToList();
        if (missing.Count == 0)
            return titles;

        var found = (await WithImagesAsync(missing, cancellationToken)).ToDictionary(t => t.ExternalId);
        return titles
            .Select(t => t.MediaType == MediaType.MusicArtist && found.TryGetValue(t.ExternalId, out var artist) ? artist : t)
            .ToList();
    }

    private async Task<ExternalTitleDetails?> GetArtistAsync(string id, CancellationToken cancellationToken)
    {
        var mirrored = await FromMirrorAsync("artist", () => _mirror.GetArtistAsync(id, cancellationToken), cancellationToken);
        if (mirrored is not null)
        {
            var known = await WithReadableNamesAsync([mirrored.Title], cancellationToken);
            return mirrored with { Title = (await WithMissingImagesAsync(known, cancellationToken))[0] };
        }

        using var found = await GetMusicBrainzAsync($"artist/{Uri.EscapeDataString(id)}?inc=genres", cancellationToken);
        if (found is null || ReadString(found.RootElement, "name") is not { } name)
            return null;

        var root = found.RootElement;
        var facts = new[] { ReadString(root, "disambiguation"), ReadString(Property(root, "area"), "name") }
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .ToList();
        var artist = Artist(id, name, facts.Count > 0 ? string.Join(" - ", facts) : null);
        var withImage = (await WithImagesAsync(await WithReadableNamesAsync([artist], cancellationToken), cancellationToken))[0];
        return new ExternalTitleDetails(withImage, ReadGenres(root), null, null, null, null, null);
    }

    private async Task<ExternalTitleDetails?> GetAlbumAsync(string id, CancellationToken cancellationToken)
    {
        var mirrored = await FromMirrorAsync("album", () => _mirror.GetAlbumAsync(id, PageCoverSize, cancellationToken), cancellationToken);
        if (mirrored is not null)
            return mirrored with { Title = (await WithReadableNamesAsync([mirrored.Title], cancellationToken))[0] };

        using var found = await GetMusicBrainzAsync(
            $"release-group/{Uri.EscapeDataString(id)}?inc=artist-credits+genres", cancellationToken);
        if (found is null || ReadReleaseGroup(found.RootElement, null, PageCoverSize) is not { } read)
            return null;

        var album = (await WithReadableNamesAsync([read], cancellationToken))[0];
        var (editionId, tracks) = await ReadTracksAsync(id, cancellationToken);
        return new ExternalTitleDetails(
            album, ReadGenres(found.RootElement), null, null, null, null, null, Tracks: tracks, EditionExternalId: editionId);
    }

    // The tracks are those of the edition the album stands for (MusicEditionPicker): its
    // editions are listed first, then the one picked is read. An album without one still has its page.
    private async Task<(string? EditionId, IReadOnlyList<ExternalTrack> Tracks)> ReadTracksAsync(
        string releaseGroupId, CancellationToken cancellationToken)
    {
        try
        {
            using var editions = await GetMusicBrainzAsync(
                $"release?release-group={Uri.EscapeDataString(releaseGroupId)}&status=official&inc=media&limit=100", cancellationToken);
            var picked = MusicEditionPicker.Pick(ReadEditions(editions?.RootElement));
            if (picked is null)
                return (null, []);

            using var found = await GetMusicBrainzAsync($"release/{Uri.EscapeDataString(picked.Id)}?inc=recordings", cancellationToken);
            if (found?.RootElement is not { ValueKind: JsonValueKind.Object } release)
                return (null, []);

            var tracks = new List<ExternalTrack>();
            foreach (var medium in Items(release, "media"))
            {
                foreach (var track in Items(medium, "tracks"))
                {
                    if (ReadString(track, "title") is not { } title)
                        continue;

                    var length = Property(track, "length") is { ValueKind: JsonValueKind.Number } milliseconds
                        ? (int?)(milliseconds.GetInt64() / 1000)
                        : null;
                    tracks.Add(new ExternalTrack(tracks.Count + 1, title, length));
                }
            }

            return (picked.Id, tracks);
        }
        catch (Exception ex) when (ProviderHttp.IsFailure(ex, cancellationToken))
        {
            _logger.LogDebug(ex, "The tracks of album {ReleaseGroupId} could not be read", releaseGroupId);
            return (null, []);
        }
    }

    /// <summary>The editions of an answer of <c>release?release-group=</c>, each with its number of tracks.</summary>
    internal static IReadOnlyList<MusicEdition> ReadEditions(JsonElement? answer)
    {
        var editions = new List<MusicEdition>();
        foreach (var release in Items(answer, "releases"))
        {
            if (ReadString(release, "id") is not { } id)
                continue;

            var trackCount = 0;
            foreach (var medium in Items(release, "media"))
            {
                if (Property(medium, "track-count") is { ValueKind: JsonValueKind.Number } count)
                    trackCount += count.GetInt32();
            }

            editions.Add(new MusicEdition(
                id,
                string.Equals(ReadString(release, "status"), "Official", StringComparison.OrdinalIgnoreCase),
                ReadString(release, "date"),
                trackCount));
        }

        return editions;
    }

    /// <summary>
    /// Gives each artist its picture. The copy of MusicBrainz has one for nearly every artist
    /// people listen to; the ones it has none for are asked to Wikidata, all at once, which
    /// often refuses to answer. An artist without one, or a failure, leaves the artists as
    /// they came.
    /// </summary>
    private async Task<IReadOnlyList<ExternalTitle>> WithImagesAsync(IReadOnlyList<ExternalTitle> artists, CancellationToken cancellationToken)
    {
        if (artists.Count == 0)
            return artists;

        var ids = artists.Select(a => a.ExternalId).Where(id => Guid.TryParse(id, out _)).Distinct().ToList();
        var images = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (_mirror.IsAvailable)
        {
            foreach (var (id, picture) in await _mirror.GetArtistPicturesAsync(ids, cancellationToken))
                images[id] = picture;
        }

        try
        {
            foreach (var batch in ids.Where(id => !images.ContainsKey(id)).Chunk(ImageBatchSize))
            {
                var values = string.Join(' ', batch.Select(id => $"\"{id}\""));
                var sparql = $"SELECT ?mbid ?image WHERE {{ VALUES ?mbid {{ {values} }} ?item wdt:P434 ?mbid; wdt:P18 ?image }}";
                await _rateLimiter.WaitAsync(WikidataQueryHost, interactive: true, cancellationToken);
                using var found = await GetAsync(
                    $"{WikidataSparqlUrl}?format=json&query={Uri.EscapeDataString(sparql)}", cancellationToken);
                foreach (var binding in Items(Property(found?.RootElement, "results"), "bindings"))
                {
                    var id = ReadString(Property(binding, "mbid"), "value");
                    var image = ReadString(Property(binding, "image"), "value");
                    if (id is not null && image is not null)
                        images.TryAdd(id, ToImageUrl(image));
                }
            }
        }
        catch (Exception ex) when (ProviderHttp.IsFailure(ex, cancellationToken))
        {
            _logger.LogDebug(ex, "The pictures of {Count} artists could not be read at Wikidata", artists.Count);
        }

        return artists
            .Select(a => images.TryGetValue(a.ExternalId, out var image) ? a with { PosterUrl = image } : a)
            .ToList();
    }

    /// <summary>
    /// MusicBrainz names an artist as the artist writes it: in Japanese, Korean or Cyrillic
    /// for many. Those get the English name Wikidata has for them, a few dozen artists per
    /// call; so does the artist under an album. The title of an album has no other writing
    /// anywhere and stays. An artist Wikidata does not know, or a failure, keeps the name it came with.
    /// </summary>
    internal async Task<IReadOnlyList<ExternalTitle>> WithReadableNamesAsync(
        IReadOnlyList<ExternalTitle> titles, CancellationToken cancellationToken)
    {
        var ids = titles
            .Select(UnreadableArtistId)
            .Where(id => Guid.TryParse(id, out _))
            .Select(id => id!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxNameLookups)
            .ToList();
        if (ids.Count == 0)
            return titles;

        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var batch in ids.Chunk(ImageBatchSize))
            {
                var values = string.Join(' ', batch.Select(id => $"\"{id}\""));
                var sparql = $"SELECT ?mbid ?name WHERE {{ VALUES ?mbid {{ {values} }} ?item wdt:P434 ?mbid; rdfs:label ?name FILTER(LANG(?name) = \"en\") }}";
                await _rateLimiter.WaitAsync(WikidataQueryHost, interactive: true, cancellationToken);
                using var found = await GetAsync(
                    $"{WikidataSparqlUrl}?format=json&query={Uri.EscapeDataString(sparql)}", cancellationToken);
                foreach (var binding in Items(Property(found?.RootElement, "results"), "bindings"))
                {
                    var id = ReadString(Property(binding, "mbid"), "value");
                    var name = ReadString(Property(binding, "name"), "value");
                    if (id is not null && !string.IsNullOrWhiteSpace(name) && !ExternalTitleScripts.IsUnreadable(name))
                        names.TryAdd(id, name);
                }
            }
        }
        catch (Exception ex) when (ProviderHttp.IsFailure(ex, cancellationToken))
        {
            _logger.LogDebug(ex, "The names of {Count} artists could not be read at Wikidata", ids.Count);
        }

        if (names.Count == 0)
            return titles;

        return titles
            .Select(t => UnreadableArtistId(t) is { } id && names.TryGetValue(id, out var name)
                ? t.MediaType == MediaType.MusicArtist ? t with { Title = name } : t with { Subtitle = name }
                : t)
            .ToList();
    }

    // The artist whose name nobody reads in Latin letters: the artist itself, or the one an album is under.
    private static string? UnreadableArtistId(ExternalTitle title) => title.MediaType switch
    {
        MediaType.MusicArtist when ExternalTitleScripts.IsUnreadable(title.Title) => title.ExternalId,
        MediaType.MusicAlbum when ExternalTitleScripts.IsUnreadable(title.Subtitle) => title.ParentExternalId,
        _ => null
    };

    // Wikimedia Commons serves a file at the width asked for from this address.
    private static string ToImageUrl(string commonsUrl) =>
        $"{ProviderHttp.ToHttps(commonsUrl)}?width={ArtistImageWidth.ToString(CultureInfo.InvariantCulture)}";

    private static ExternalTitle Artist(string id, string name, string? about) =>
        new(MediaType.MusicArtist, id, name, null, null, null, string.IsNullOrWhiteSpace(about) ? null : about, null);

    private static List<string> ReadGenres(JsonElement root) =>
        Items(root, "genres")
            .Select(g => (Name: ReadString(g, "name"), Count: ReadInt(g, "count")))
            .Where(g => !string.IsNullOrWhiteSpace(g.Name))
            .OrderByDescending(g => g.Count)
            .Take(5)
            .Select(g => char.ToUpperInvariant(g.Name![0]) + g.Name[1..])
            .ToList();

    // Someone is waiting for the answer: the call goes before the ones the library queued.
    // MusicBrainz answers 503 to a call that came too soon after another: it is sent once more.
    private async Task<JsonDocument?> GetMusicBrainzAsync(string pathAndQuery, CancellationToken cancellationToken)
    {
        var separator = pathAndQuery.Contains('?') ? '&' : '?';
        var address = $"{MusicBrainzUrl}/{pathAndQuery}{separator}fmt=json";
        await _rateLimiter.WaitAsync(MusicBrainzHost, interactive: true, cancellationToken);
        try
        {
            return await GetAsync(address, cancellationToken);
        }
        catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.ServiceUnavailable or HttpStatusCode.TooManyRequests)
        {
            _rateLimiter.ReportRetryAfter(MusicBrainzHost, _retryDelay);
            await _rateLimiter.WaitAsync(MusicBrainzHost, interactive: true, cancellationToken);
            return await GetAsync(address, cancellationToken);
        }
    }

    /// <summary>Null when the service has nothing at this address (404, or 204 for a list not computed yet).</summary>
    private Task<JsonDocument?> GetAsync(string address, CancellationToken cancellationToken) =>
        ProviderHttp.WithDeadlineAsync(
            _httpClient,
            async token =>
            {
                using var response = await _httpClient.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, token);
                if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.NoContent or HttpStatusCode.BadRequest)
                    return null;

                response.EnsureSuccessStatusCode();
                EnsureJson(response);
                await using var stream = await response.Content.ReadAsStreamAsync(token);
                return await JsonDocument.ParseAsync(stream, cancellationToken: token);
            },
            cancellationToken);

    /// <summary>
    /// A service that answers 200 with a page instead of data (a verification page of its host,
    /// a maintenance page) is out of reach, not a parsing problem.
    /// </summary>
    internal static void EnsureJson(HttpResponseMessage response)
    {
        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (mediaType is null || mediaType.Contains("json", StringComparison.OrdinalIgnoreCase))
            return;

        throw new HttpRequestException(
            $"{response.RequestMessage?.RequestUri?.Host} answered {mediaType} instead of JSON: the service is not serving its API right now");
    }

    private static JsonElement Property(JsonElement? element, string name) =>
        element is { ValueKind: JsonValueKind.Object } value && value.TryGetProperty(name, out var property) ? property : default;

    private static IEnumerable<JsonElement> Items(JsonElement? element, string name) =>
        Property(element, name) is { ValueKind: JsonValueKind.Array } array ? array.EnumerateArray() : [];

    private static string? ReadString(JsonElement element, string name) =>
        Property(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static long? ReadLong(JsonElement element, string name) =>
        Property(element, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt64(out var number) ? number : null;

    private static int ReadInt(JsonElement element, string name) =>
        Property(element, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var number) ? number : 0;

    private static string? FirstString(JsonElement element, string name) =>
        Items(element, name).Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString()).FirstOrDefault();

    private sealed record FreshReleasesAnswer(FreshReleasesPayload? Payload);

    private sealed record FreshReleasesPayload(List<FreshRelease>? Releases);

    private sealed record FreshRelease(
        string? ReleaseGroupMbid,
        string? ReleaseName,
        string? ArtistCreditName,
        List<string>? ArtistMbids,
        string? ReleaseDate,
        string? ReleaseGroupPrimaryType,
        string? ReleaseGroupSecondaryType,
        long? CaaId,
        string? CaaReleaseMbid);
}
