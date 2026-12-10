using System.Globalization;
using K7.Server.Application.Common.Extensions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Medias.Services;
using K7.Server.Application.Features.Restrictions.Services;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Restrictions;
using K7.Server.Domain.Settings;
using K7.Shared.Dtos.Discovery;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.Discovery.Services;

/// <summary>
/// Reads titles at the metadata provider for every feature that shows something outside the
/// catalog. It keeps the answers, so a page of carousels costs a few calls the first time and
/// none after, and it applies the age restriction of the viewer. Movies and series come from
/// one provider, artists and albums from another (<see cref="ExternalMusicCatalogService"/>):
/// a title is read at the one of its kind.
/// </summary>
public sealed class ExternalCatalogService(
    IExternalCatalogProvider provider,
    ExternalMusicCatalogService music,
    IServerSettingsService serverSettings,
    IDiscoverySettingsService discoverySettings,
    IBoundedMemoryCache cache,
    TimeProvider timeProvider,
    ILogger<ExternalCatalogService> logger)
{
    // A certification is read on the details of each title: a few at a time is enough.
    private const int DetailsParallelism = 5;

    // Under this many titles in the languages of the account, the trending list is completed.
    private const int TrendingFillSize = 20;

    // The details of a title change less than a list: they are kept a day at least.
    private static readonly TimeSpan _minDetailsCacheDuration = TimeSpan.FromHours(24);
    private static readonly TimeSpan _searchCacheDuration = TimeSpan.FromMinutes(10);

    // A failed read is retried sooner than a good answer is refreshed.
    private static readonly TimeSpan _failureCacheDuration = TimeSpan.FromMinutes(5);

    /// <summary>The provider of the movies and the series.</summary>
    public string ProviderName => provider.ProviderName;

    /// <summary>The provider whose identifiers name the titles of one kind.</summary>
    public string GetProviderName(MediaType mediaType) =>
        ExternalMusicCatalogService.IsMusic(mediaType) ? music.ProviderName : provider.ProviderName;

    /// <summary>
    /// True for the one spelling of the identifier of a movie or a series. "0550" names the
    /// same title as "550" at the provider: taken as it comes, it would pass for a title
    /// nobody asked for and the server does not have.
    /// </summary>
    public static bool IsIdentifier(string? externalId) =>
        int.TryParse(externalId, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
        && id > 0
        && string.Equals(id.ToString(CultureInfo.InvariantCulture), externalId, StringComparison.Ordinal);

    public async Task<ExternalTitleDetails?> GetDetailsAsync(
        MediaType mediaType, string externalId, CancellationToken cancellationToken = default)
    {
        if (ExternalMusicCatalogService.IsMusic(mediaType))
            return await music.GetDetailsAsync(mediaType, externalId, cancellationToken);

        if (!IsIdentifier(externalId))
            return null;

        var language = await GetLanguageAsync(cancellationToken);
        var cacheKey = $"external-title|{provider.ProviderName}|{mediaType}|{externalId}|{language}";
        if (cache.TryGetValue(cacheKey, out var cached) && cached is DetailsEntry entry)
            return entry.Details;

        ExternalTitleDetails? details = null;
        var failed = false;
        try
        {
            details = await provider.GetDetailsAsync(mediaType, externalId, language, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Title {ExternalId} ({MediaType}) could not be read at {Provider}", externalId, mediaType, provider.ProviderName);
            failed = true;
        }

        cache.SetWithSize(
            cacheKey, new DetailsEntry(details), failed ? _failureCacheDuration : await GetDetailsDurationAsync(cancellationToken));
        return details;
    }

    public Task<IReadOnlyList<ExternalTitle>> GetRecommendationsAsync(
        MediaType mediaType, string externalId, CancellationToken cancellationToken = default) =>
        GetListAsync(
            $"recommendations|{mediaType}|{externalId}",
            null,
            language => provider.GetRecommendationsAsync(mediaType, externalId, language, cancellationToken),
            cancellationToken);

    /// <summary>
    /// What is watched the most right now: the movies or the series only when
    /// <paramref name="mediaType"/> names one, both when it is null. When
    /// <paramref name="preferences"/> name original languages, the titles in another one are
    /// left out, and the most popular titles of the same kind in those languages complete the
    /// list so the row does not come out thin. The list of the provider is kept once for both
    /// kinds; the kind is picked after it.
    /// </summary>
    public async Task<IReadOnlyList<ExternalTitle>> GetTrendingAsync(
        DiscoveryPreferencesDto? preferences = null, MediaType? mediaType = null, CancellationToken cancellationToken = default)
    {
        var trending = await GetListAsync(
            "trending",
            null,
            language => provider.GetTrendingAsync(language, cancellationToken),
            cancellationToken);
        var ofKind = trending.Where(t => mediaType is null || t.MediaType == mediaType).ToList();

        var languages = DiscoveryPreferencesRules.NormalizeLanguages(preferences?.Languages);
        if (languages.Count == 0)
            return ofKind;

        var kept = ofKind
            .Where(t => string.IsNullOrEmpty(t.OriginalLanguage) || languages.Contains(t.OriginalLanguage.ToLowerInvariant()))
            .ToList();
        if (kept.Count >= TrendingFillSize)
            return kept;

        var popular = await BrowseKindsAsync(ExternalBrowsePeriod.Any, preferences, mediaType, cancellationToken);
        return kept
            .Concat(popular)
            .DistinctBy(t => (t.MediaType, t.ExternalId))
            .ToList();
    }

    /// <summary>Who a person is at the provider. Null when it does not know them or did not answer.</summary>
    public async Task<ExternalPerson?> GetPersonAsync(string personExternalId, CancellationToken cancellationToken = default)
    {
        var language = await GetLanguageAsync(cancellationToken);
        var cacheKey = $"external-person|{provider.ProviderName}|{personExternalId}|{language}";
        if (cache.TryGetValue(cacheKey, out var cached) && cached is PersonEntry entry)
            return entry.Person;

        ExternalPerson? person = null;
        var failed = false;
        try
        {
            person = await provider.GetPersonAsync(personExternalId, language, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Person {ExternalId} could not be read at {Provider}", personExternalId, provider.ProviderName);
            failed = true;
        }

        cache.SetWithSize(
            cacheKey, new PersonEntry(person), failed ? _failureCacheDuration : await GetDetailsDurationAsync(cancellationToken));
        return person;
    }

    public Task<IReadOnlyList<ExternalTitle>> GetPersonTitlesAsync(
        string personExternalId, CancellationToken cancellationToken = default) =>
        GetListAsync(
            $"person|{personExternalId}",
            null,
            language => provider.GetPersonTitlesAsync(personExternalId, language, cancellationToken),
            cancellationToken);

    /// <summary>
    /// The titles of a genre an account likes, for one tab of the page and in the languages it
    /// chose: asked of the provider that way, so that the row is not what is left of a list of
    /// every kind and every language.
    /// </summary>
    public Task<IReadOnlyList<ExternalTitle>> GetGenreTitlesAsync(
        string genreName, DiscoveryPreferencesDto? preferences, MediaType? mediaType, CancellationToken cancellationToken = default)
    {
        var languages = DiscoveryPreferencesRules.NormalizeLanguages(preferences?.Languages);
        return GetListAsync(
            $"genre|{genreName.Trim().ToLowerInvariant()}|{mediaType?.ToString() ?? "all"}|{string.Join(',', languages)}",
            null,
            language => provider.GetGenreTitlesAsync(genreName, mediaType, languages, language, cancellationToken),
            cancellationToken);
    }

    public Task<IReadOnlyList<ExternalTitle>> SearchAsync(string query, CancellationToken cancellationToken = default) =>
        GetListAsync(
            $"search|{query.Trim().ToLowerInvariant()}",
            _searchCacheDuration,
            language => provider.SearchAsync(query.Trim(), language, cancellationToken),
            cancellationToken);

    /// <summary>
    /// One page of the Browse view, narrowed to the languages and the country of
    /// <paramref name="preferences"/>. The day is part of what is kept: upcoming titles change with it.
    /// Albums are read at the music provider, which has neither languages nor countries.
    /// </summary>
    public async Task<ExternalTitlePage> BrowseAsync(
        ExternalBrowseRequest request, DiscoveryPreferencesDto? preferences = null, CancellationToken cancellationToken = default)
    {
        if (ExternalMusicCatalogService.IsMusic(request.MediaType))
            return await music.BrowseAlbumsAsync(request, cancellationToken);

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var scope = new ExternalBrowseScope(
            today,
            DiscoveryPreferencesRules.NormalizeLanguages(preferences?.Languages),
            DiscoveryPreferencesRules.NormalizeRegion(preferences?.Region));
        var language = await GetLanguageAsync(cancellationToken);
        var cacheKey = string.Join(
            '|',
            "external-browse",
            provider.ProviderName,
            request.MediaType,
            request.GenreId?.Trim(),
            request.Period,
            request.Year,
            request.Sort,
            request.Descending,
            request.Page,
            request.Period == ExternalBrowsePeriod.Any ? null : today.DayNumber,
            string.Join(',', scope.OriginalLanguages),
            scope.Region,
            language);
        if (cache.TryGetValue(cacheKey, out var cached) && cached is ExternalTitlePage cachedPage)
            return cachedPage;

        var page = ExternalTitlePage.Empty;
        var failed = false;
        try
        {
            page = await provider.BrowseAsync(request, scope, language, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Page {Page} of {MediaType} could not be read at {Provider}", request.Page, request.MediaType, provider.ProviderName);
            failed = true;
        }

        cache.SetWithSize(cacheKey, page, failed ? _failureCacheDuration : await GetListDurationAsync(cancellationToken));
        return page;
    }

    /// <summary>
    /// Titles that are not out yet, the most awaited first: the movies or the series only when
    /// <paramref name="mediaType"/> names one, both alternated when it is null.
    /// </summary>
    public Task<IReadOnlyList<ExternalTitle>> GetUpcomingAsync(
        DiscoveryPreferencesDto? preferences = null, MediaType? mediaType = null, CancellationToken cancellationToken = default) =>
        BrowseKindsAsync(ExternalBrowsePeriod.Upcoming, preferences, mediaType, cancellationToken);

    // The first page of the Browse view for one kind, or of both kinds alternated.
    private async Task<IReadOnlyList<ExternalTitle>> BrowseKindsAsync(
        ExternalBrowsePeriod period, DiscoveryPreferencesDto? preferences, MediaType? mediaType, CancellationToken cancellationToken)
    {
        if (mediaType is { } only)
            return (await BrowseAsync(new ExternalBrowseRequest { MediaType = only, Period = period }, preferences, cancellationToken)).Titles;

        var movies = await BrowseAsync(
            new ExternalBrowseRequest { MediaType = MediaType.Movie, Period = period }, preferences, cancellationToken);
        var shows = await BrowseAsync(
            new ExternalBrowseRequest { MediaType = MediaType.Serie, Period = period }, preferences, cancellationToken);

        return Alternate(movies.Titles, shows.Titles);
    }

    public async Task<IReadOnlyList<ExternalGenre>> GetGenresAsync(MediaType mediaType, CancellationToken cancellationToken = default)
    {
        var language = await GetLanguageAsync(cancellationToken);
        if (ExternalMusicCatalogService.IsMusic(mediaType))
            return MusicBrowseGenres.For(language);

        var cacheKey = $"external-genres|{provider.ProviderName}|{mediaType}|{language}";
        if (cache.TryGetValue(cacheKey, out var cached) && cached is IReadOnlyList<ExternalGenre> cachedGenres)
            return cachedGenres;

        IReadOnlyList<ExternalGenre> genres = [];
        var failed = false;
        try
        {
            genres = await provider.GetGenresAsync(mediaType, language, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Genres of {MediaType} could not be read at {Provider}", mediaType, provider.ProviderName);
            failed = true;
        }

        cache.SetWithSize(cacheKey, genres, failed ? _failureCacheDuration : await GetDetailsDurationAsync(cancellationToken));
        return genres;
    }

    /// <summary>
    /// Keeps the titles the viewer may see, in order, up to <paramref name="limit"/>. Adult
    /// titles are always dropped. Under an age restriction the certification of each title is
    /// read, which costs one provider call per title the first time.
    /// </summary>
    public async Task<IReadOnlyList<ExternalTitle>> FilterAsync(
        IEnumerable<ExternalTitle> titles,
        AgeRestrictionGate? ageGate,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var candidates = titles.Where(t => !t.Adult).ToList();
        if (ageGate is null)
            return candidates.Take(limit).ToList();

        // An artist or an album has no certification: under an age restriction it is unrated,
        // which is known without asking the provider.
        if (candidates.Count > 0 && candidates.All(t => ExternalMusicCatalogService.IsMusic(t.MediaType)))
            return ageGate.HideUnratedTitles ? [] : candidates.Take(limit).ToList();

        var allowed = new List<ExternalTitle>(limit);
        foreach (var chunk in candidates.Chunk(DetailsParallelism))
        {
            var details = await Task.WhenAll(chunk.Select(t => GetDetailsAsync(t.MediaType, t.ExternalId, cancellationToken)));
            for (var i = 0; i < chunk.Length; i++)
            {
                if (details[i] is { } titleDetails && IsAllowed(titleDetails, ageGate))
                    allowed.Add(chunk[i]);
            }

            if (allowed.Count >= limit)
                break;
        }

        return allowed.Take(limit).ToList();
    }

    public bool IsAllowed(ExternalTitleDetails details, AgeRestrictionGate? ageGate)
    {
        if (details.Title.Adult)
            return false;

        if (ageGate is null)
            return true;

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        return IsAllowed(details.ContentRating, ageGate, today);
    }

    /// <summary>Same rule as the catalog: a certification the server cannot read counts as unrated.</summary>
    public static bool IsAllowed(string? contentRating, AgeRestrictionGate ageGate, DateOnly today)
    {
        var minimumAge = string.IsNullOrWhiteSpace(contentRating)
            ? null
            : ContentRatingAgeMap.TryGetMinimumAge(MetadataTagNormalizer.NormalizeKey(contentRating));

        if (minimumAge is null)
            return !ageGate.HideUnratedTitles;

        return minimumAge.Value <= AgeCalculator.GetCompletedYears(ageGate.DateOfBirth, today);
    }

    private static List<ExternalTitle> Alternate(IReadOnlyList<ExternalTitle> movies, IReadOnlyList<ExternalTitle> shows)
    {
        var titles = new List<ExternalTitle>(movies.Count + shows.Count);
        for (var i = 0; i < Math.Max(movies.Count, shows.Count); i++)
        {
            if (i < movies.Count)
                titles.Add(movies[i]);
            if (i < shows.Count)
                titles.Add(shows[i]);
        }

        return titles;
    }

    private async Task<IReadOnlyList<ExternalTitle>> GetListAsync(
        string key,
        TimeSpan? duration,
        Func<string, Task<IReadOnlyList<ExternalTitle>>> read,
        CancellationToken cancellationToken)
    {
        var language = await GetLanguageAsync(cancellationToken);
        var cacheKey = $"external-titles|{provider.ProviderName}|{key}|{language}";
        if (cache.TryGetValue(cacheKey, out var cached) && cached is IReadOnlyList<ExternalTitle> cachedTitles)
            return cachedTitles;

        IReadOnlyList<ExternalTitle> titles = [];
        var failed = false;
        try
        {
            titles = await read(language);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "List {Key} could not be read at {Provider}", key, provider.ProviderName);
            failed = true;
        }

        cache.SetWithSize(
            cacheKey, titles, failed ? _failureCacheDuration : duration ?? await GetListDurationAsync(cancellationToken));
        return titles;
    }

    // The administrator chooses how long a list is kept. A change applies to what is read after it.
    private async Task<TimeSpan> GetListDurationAsync(CancellationToken cancellationToken)
    {
        var settings = await discoverySettings.GetAsync(cancellationToken);
        return TimeSpan.FromHours(DiscoveryCacheRules.Normalize(settings.CatalogCacheHours));
    }

    private async Task<TimeSpan> GetDetailsDurationAsync(CancellationToken cancellationToken)
    {
        var duration = await GetListDurationAsync(cancellationToken);
        return duration > _minDetailsCacheDuration ? duration : _minDetailsCacheDuration;
    }

    private async Task<string> GetLanguageAsync(CancellationToken cancellationToken) =>
        await serverSettings.GetAsync(ServerSettingKeys.DefaultLanguage, cancellationToken) ?? "en";

    // A title the provider does not know is kept too, so it is not asked again at once.
    private sealed record DetailsEntry(ExternalTitleDetails? Details);

    private sealed record PersonEntry(ExternalPerson? Person);
}
