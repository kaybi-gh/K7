using System.Collections.Concurrent;
using K7.Server.Application.Common.Extensions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Services;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.Discovery.Services;

/// <summary>
/// Reads artists and albums at the music provider for every feature that shows music outside
/// the catalog. Its sources are slow, so every answer is kept: a list as long as the
/// administrator chose, an artist or an album a day at least. An answer that got old is
/// still given while a new one is read behind, so a page waits only the first time. A read
/// goes on when the caller left, and two callers asking the same thing share one read.
/// </summary>
public sealed class ExternalMusicCatalogService(
    IExternalMusicCatalogProvider provider,
    IDiscoverySettingsService discoverySettings,
    IBoundedMemoryCache cache,
    TimeProvider timeProvider,
    ILogger<ExternalMusicCatalogService> logger)
{
    /// <summary>How far back the new releases go.</summary>
    public const int FreshReleaseDays = 30;

    private static readonly TimeSpan _minDetailsCacheDuration = TimeSpan.FromHours(24);
    private static readonly TimeSpan _searchCacheDuration = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan _failureCacheDuration = TimeSpan.FromSeconds(30);

    // How long an answer that got old is still given while a new one is read.
    private static readonly TimeSpan _staleDuration = TimeSpan.FromDays(7);

    // The reads under way, by what they read. One process has one cache, so one set of reads.
    private static readonly ConcurrentDictionary<(IBoundedMemoryCache Cache, string Key), Lazy<Task>> _reads = new();

    private Task<TimeSpan>? _listDuration;

    public string ProviderName => provider.ProviderName;

    public static bool IsMusic(MediaType mediaType) => mediaType is MediaType.MusicArtist or MediaType.MusicAlbum;

    /// <summary>Null when the provider does not know the title, and also when it could not be asked.</summary>
    public async Task<ExternalTitleDetails?> GetDetailsAsync(
        MediaType mediaType, string externalId, CancellationToken cancellationToken = default) =>
        (await ReadDetailsAsync(mediaType, externalId, cancellationToken))?.Value?.Details;

    /// <summary>
    /// True when the provider could not be asked about this title a moment ago: "not known"
    /// is then not what <see cref="GetDetailsAsync"/> meant by null.
    /// </summary>
    public bool CouldNotRead(MediaType mediaType, string externalId) =>
        cache.TryGetValue(DetailsCacheKey(mediaType, externalId), out var cached) && cached is Entry<DetailsEntry> { Failed: true };

    public Task<IReadOnlyList<ExternalTitle>> SearchAsync(string query, CancellationToken cancellationToken = default) =>
        GetListAsync(
            $"search|{query.Trim().ToLowerInvariant()}",
            () => Task.FromResult(_searchCacheDuration),
            token => provider.SearchAsync(query.Trim(), token),
            cancellationToken);

    /// <summary>Everything an artist released, latest first.</summary>
    public async Task<IReadOnlyList<ExternalTitle>> GetArtistReleasesAsync(
        string artistExternalId, CancellationToken cancellationToken = default)
    {
        if (!IsIdentifier(artistExternalId))
            return [];

        return await GetListAsync(
            $"artist-releases|{artistExternalId}", GetDetailsDurationAsync, token => provider.GetArtistReleasesAsync(artistExternalId, token), cancellationToken);
    }

    /// <summary>
    /// Same, read again and thrown when the provider fails: a caller that acts on the list
    /// must not take a failure for an artist that released nothing.
    /// </summary>
    public async Task<IReadOnlyList<ExternalTitle>> ReadArtistReleasesAsync(
        string artistExternalId, CancellationToken cancellationToken = default)
    {
        var releases = await provider.GetArtistReleasesAsync(artistExternalId, cancellationToken);
        Store(ListCacheKey($"artist-releases|{artistExternalId}"), releases, await GetDetailsDurationAsync());
        return releases;
    }

    public Task<IReadOnlyList<ExternalTitle>> GetTrendingArtistsAsync(CancellationToken cancellationToken = default) =>
        GetListAsync("trending-artists", GetListDurationAsync, provider.GetTrendingArtistsAsync, cancellationToken);

    public Task<IReadOnlyList<ExternalTitle>> GetTrendingAlbumsAsync(CancellationToken cancellationToken = default) =>
        GetListAsync("trending-albums", GetListDurationAsync, provider.GetTrendingAlbumsAsync, cancellationToken);

    /// <summary>The artists listened to the most over a month, the most listened first, without their picture.</summary>
    public Task<IReadOnlyList<ExternalTitle>> GetPopularArtistsAsync(CancellationToken cancellationToken = default) =>
        GetListAsync("popular-artists", GetListDurationAsync, provider.GetPopularArtistsAsync, cancellationToken);

    /// <summary>Everything that came out lately, latest first, whoever made it.</summary>
    public Task<IReadOnlyList<ExternalTitle>> GetFreshReleasesAsync(CancellationToken cancellationToken = default) =>
        GetListAsync(
            "fresh-releases", GetListDurationAsync, token => provider.GetFreshReleasesAsync(FreshReleaseDays, token), cancellationToken);

    /// <summary>
    /// One page of the albums of the Browse view, ordered by date as <paramref name="request"/>
    /// asks. The provider has no order of its own to give: the page is the one it served for
    /// the filters, ordered here, so the page is kept once whatever the direction.
    /// </summary>
    public async Task<ExternalTitlePage> BrowseAlbumsAsync(ExternalBrowseRequest request, CancellationToken cancellationToken = default)
    {
        var key = string.Join(
            '|', "browse", request.GenreId?.Trim().ToLowerInvariant(), request.ReleaseKind, request.Decade, request.Page);
        var page = (await GetAsync(
            ListCacheKey(key),
            key,
            GetListDurationAsync,
            token => provider.BrowseAlbumsAsync(request, token),
            ExternalTitlePage.Empty,
            cancellationToken)).Value;

        return OrderByDate(page, request.Descending);
    }

    /// <summary>
    /// The titles of a page by date of release, the latest first when <paramref name="descending"/>.
    /// A title the provider gives only the year of counts as released on its first day; one
    /// without a date comes last either way.
    /// </summary>
    public static ExternalTitlePage OrderByDate(ExternalTitlePage page, bool descending)
    {
        static DateOnly? DateOf(ExternalTitle title) =>
            title.ReleaseDate ?? (title.ReleaseYear is { } year ? new DateOnly(year, 1, 1) : null);

        var dated = page.Titles.Where(t => DateOf(t) is not null);
        var ordered = descending ? dated.OrderByDescending(DateOf) : dated.OrderBy(DateOf);
        return page with { Titles = [.. ordered, .. page.Titles.Where(t => DateOf(t) is null)] };
    }

    /// <summary>
    /// Reads the lists that are the same for everybody, all at once, so that they are there
    /// when somebody opens the page. A list that is still fresh is not read again.
    /// </summary>
    public async Task WarmAsync(CancellationToken cancellationToken = default)
    {
        // Nobody is waiting for these: their calls go after the ones of the pages.
        using var background = OutboundRateLimiter.BeginBackground();
        await Task.WhenAll(
            GetTrendingArtistsAsync(cancellationToken),
            GetTrendingAlbumsAsync(cancellationToken),
            GetPopularArtistsAsync(cancellationToken),
            GetFreshReleasesAsync(cancellationToken));
    }

    public async Task<IReadOnlyList<ExternalTitle>> GetSimilarArtistsAsync(
        string artistExternalId, CancellationToken cancellationToken = default) =>
        !IsIdentifier(artistExternalId)
            ? []
            : await GetListAsync(
                $"similar-artists|{artistExternalId}",
                GetDetailsDurationAsync,
                token => provider.GetSimilarArtistsAsync(artistExternalId, token),
                cancellationToken);

    /// <summary>The provider names everything by a GUID: anything else is not asked.</summary>
    // One spelling only: an identifier written in capitals names the same title, and would
    // pass for another one wherever identifiers are compared as text.
    public static bool IsIdentifier(string? externalId) =>
        Guid.TryParseExact(externalId, "D", out var id) && string.Equals(id.ToString("D"), externalId, StringComparison.Ordinal);

    private string ListCacheKey(string key) => $"external-music-list|{provider.ProviderName}|{key}";

    private string DetailsCacheKey(MediaType mediaType, string externalId) =>
        $"external-music|{provider.ProviderName}|{mediaType}|{externalId}";

    private async Task<Entry<DetailsEntry>?> ReadDetailsAsync(
        MediaType mediaType, string externalId, CancellationToken cancellationToken)
    {
        if (!IsMusic(mediaType) || !IsIdentifier(externalId))
            return null;

        return await GetAsync(
            DetailsCacheKey(mediaType, externalId),
            $"{mediaType} {externalId}",
            GetDetailsDurationAsync,
            async token => new DetailsEntry(await provider.GetDetailsAsync(mediaType, externalId, token)),
            new DetailsEntry(null),
            cancellationToken);
    }

    private async Task<IReadOnlyList<ExternalTitle>> GetListAsync(
        string key,
        Func<Task<TimeSpan>> duration,
        Func<CancellationToken, Task<IReadOnlyList<ExternalTitle>>> read,
        CancellationToken cancellationToken) =>
        (await GetAsync(ListCacheKey(key), key, duration, read, [], cancellationToken)).Value;

    private async Task<Entry<T>> GetAsync<T>(
        string cacheKey,
        string what,
        Func<Task<TimeSpan>> duration,
        Func<CancellationToken, Task<T>> read,
        T empty,
        CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(cacheKey, out var cached) && cached is Entry<T> entry)
        {
            if (entry.FreshUntil > timeProvider.GetUtcNow())
                return entry;

            // Old, but there: it is given now, and the next caller gets the new one. A failure
            // is not an answer worth giving again: that one is read anew and waited for.
            if (!entry.Failed)
            {
                _ = ReadOnceAsync(cacheKey, what, await duration(), read, entry, empty);
                return entry;
            }
        }

        return await ReadOnceAsync(cacheKey, what, await duration(), read, null, empty).WaitAsync(cancellationToken);
    }

    // The read does not stop when its caller leaves the page: what it brings serves the next
    // one, and a slow source would otherwise never get to answer.
    private Task<Entry<T>> ReadOnceAsync<T>(
        string cacheKey,
        string what,
        TimeSpan duration,
        Func<CancellationToken, Task<T>> read,
        Entry<T>? old,
        T empty)
    {
        var gate = (cache, cacheKey);
        var reading = _reads.GetOrAdd(gate, _ => new Lazy<Task>(() => Task.Run(async () =>
        {
            try
            {
                return Store(cacheKey, await read(CancellationToken.None), duration);
            }
            catch (Exception ex)
            {
                // An unreachable service is expected now and then: one line, without the stack.
                if (ex is HttpRequestException or TimeoutException or OperationCanceledException)
                    logger.LogWarning("Music {What} could not be read at {Provider}: {Reason}", what, provider.ProviderName, ex.Message);
                else
                    logger.LogWarning(ex, "Music {What} could not be read at {Provider}", what, provider.ProviderName);

                // What was known stays, and the provider is asked again in a moment.
                var kept = new Entry<T>(
                    old is null ? empty : old.Value, timeProvider.GetUtcNow() + _failureCacheDuration, Failed: old is null);
                cache.SetWithSize(cacheKey, kept, old is null ? _failureCacheDuration : _staleDuration);
                return kept;
            }
            finally
            {
                _reads.TryRemove(gate, out Lazy<Task>? _);
            }
        })));

        return (Task<Entry<T>>)reading.Value;
    }

    private Entry<T> Store<T>(string cacheKey, T value, TimeSpan duration)
    {
        var entry = new Entry<T>(value, timeProvider.GetUtcNow() + duration, Failed: false);
        cache.SetWithSize(cacheKey, entry, duration + _staleDuration);
        return entry;
    }

    // Read once for the whole request: several lists are asked at the same time, and the
    // settings come from a store that takes one caller at a time.
    private Task<TimeSpan> GetListDurationAsync() => _listDuration ??= ReadListDurationAsync();

    private async Task<TimeSpan> ReadListDurationAsync()
    {
        var settings = await discoverySettings.GetAsync(CancellationToken.None);
        return TimeSpan.FromHours(DiscoveryCacheRules.Normalize(settings.CatalogCacheHours));
    }

    private async Task<TimeSpan> GetDetailsDurationAsync()
    {
        var duration = await GetListDurationAsync();
        return duration > _minDetailsCacheDuration ? duration : _minDetailsCacheDuration;
    }

    private sealed record DetailsEntry(ExternalTitleDetails? Details);

    private sealed record Entry<T>(T Value, DateTimeOffset FreshUntil, bool Failed);
}
