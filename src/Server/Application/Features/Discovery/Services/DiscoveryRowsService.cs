using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Recommendations.Services;
using K7.Server.Application.Features.Restrictions.Services;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Services;

/// <summary>
/// Builds the carousels of the Discover page: titles the server does not have, each row with
/// the reason it is shown. The reasons come from what the account watched and from its taste
/// profile, which is what a request manager outside K7 cannot know. Each tab of the page asks
/// for its own kind of title, so every row holds movies only or series only.
/// </summary>
public sealed class DiscoveryRowsService(
    IApplicationDbContext context,
    RecommendationSeedProvider seedProvider,
    ITasteProfileService tasteProfileService,
    ITraktRecommendationReader traktReader,
    ExternalCatalogService catalog,
    ExternalTitleStateResolver stateResolver,
    DiscoveryGenreRowService genreRows)
{
    public const int RowSize = 20;

    // A row with a couple of titles looks broken in a carousel: it is left out.
    public const int MinRowSize = 3;

    private const int WatchedRows = 3;
    private const int PersonRows = 2;
    private const int GenreRows = 2;
    private const int TraktTitles = 30;

    public async Task<IReadOnlyList<DiscoveryRowDto>> GetRowsAsync(
        Guid userId,
        Guid? sharedProfileId,
        AgeRestrictionGate? ageGate,
        DiscoveryPreferencesDto? preferences = null,
        MediaType? mediaType = null,
        CancellationToken cancellationToken = default)
    {
        // The kinds the account wants for that tab, in its order. A kind it turned off is not
        // even asked to the provider. Without a kind of media (an app of before the tabs), the
        // rows mix movies and series and follow the choices of the movies.
        var chosen = DiscoveryPreferencesRules.Normalize(preferences);
        var kinds = DiscoveryPreferencesRules.RowsOf(chosen, mediaType ?? MediaType.Movie)
            .Where(r => r.Enabled)
            .Select(r => r.Kind)
            .ToList();
        if (kinds.Count == 0)
            return [];

        var people = kinds.Contains(DiscoveryRowKinds.MoreFromPerson);
        var genres = kinds.Contains(DiscoveryRowKinds.BecauseYouLike);

        var plans = new List<RowPlan>();
        if (kinds.Contains(DiscoveryRowKinds.BecauseYouWatched))
            plans.AddRange(await PlanWatchedRowsAsync(userId, mediaType, cancellationToken));
        if (people || genres)
            plans.AddRange(await PlanTasteRowsAsync(userId, people, genres, mediaType, chosen, cancellationToken));
        if (kinds.Contains(DiscoveryRowKinds.Trending))
            plans.Add(new RowPlan(DiscoveryRowKinds.Trending, null, await catalog.GetTrendingAsync(chosen, mediaType, cancellationToken)));
        if (kinds.Contains(DiscoveryRowKinds.Upcoming))
            plans.Add(new RowPlan(DiscoveryRowKinds.Upcoming, null, await catalog.GetUpcomingAsync(chosen, mediaType, cancellationToken)));
        if (kinds.Contains(DiscoveryRowKinds.Trakt) && await PlanTraktRowAsync(userId, mediaType, cancellationToken) is { } traktRow)
            plans.Add(traktRow);

        // The lists of the provider mix both kinds and are kept that way: the tab keeps its own.
        if (mediaType is { } only)
            plans = [.. plans.Select(p => p with { Titles = [.. p.Titles.Where(t => t.MediaType == only)] })];

        // The rows follow the chosen order of the kinds, and the rows of personal kinds next to
        // each other come in turn, so that one reason does not fill the page. A title shown in an
        // earlier row is left out of a later one, in that order.
        plans = Arrange(plans, p => p.Kind, kinds);

        var keys = plans
            .SelectMany(p => p.Titles)
            .Select(t => new ExternalTitleKey(t.MediaType, t.ExternalId))
            .Distinct()
            .ToList();
        var states = await stateResolver.ResolveAsync(
            catalog.ProviderName, keys, userId, sharedProfileId, cancellationToken, requestOffers: true);

        var rows = new List<DiscoveryRowDto>();
        var shown = new HashSet<ExternalTitleKey>();
        foreach (var plan in plans)
        {
            // A title shows once on the page, and never when the server has it.
            var candidates = plan.Titles
                .Where(t => !states.IsInCatalog(new ExternalTitleKey(t.MediaType, t.ExternalId)))
                .Where(t => !chosen.HideRequested || states.GetRequestStatus(new ExternalTitleKey(t.MediaType, t.ExternalId)) is null)
                .Where(t => !IsNarrowedByLanguage(plan.Kind) || SpeaksOneOf(t, chosen.Languages))
                .Where(t => !shown.Contains(new ExternalTitleKey(t.MediaType, t.ExternalId)))
                .DistinctBy(t => new ExternalTitleKey(t.MediaType, t.ExternalId));

            var allowed = await catalog.FilterAsync(candidates, ageGate, RowSize, cancellationToken);
            if (allowed.Count < MinRowSize)
                continue;

            shown.UnionWith(allowed.Select(t => new ExternalTitleKey(t.MediaType, t.ExternalId)));
            rows.Add(new DiscoveryRowDto
            {
                Kind = plan.Kind,
                Subject = plan.Subject,
                Items = allowed.Select(t => ExternalTitleStateResolver.ToDto(t, states)).ToList()
            });
        }

        // A row too short goes, and the turn is taken again on the rows that are left: without
        // it, a first row of a reason dropped on one tab put the second one after the rows of
        // the next reasons, and the same reasons came in another order on each tab.
        rows = Arrange(rows, r => r.Kind, kinds);

        // The genres lead to the Browse view of one kind: the mixed rows of an older app, which
        // would not know this row either, have none.
        if (mediaType is { } tab
            && kinds.Contains(DiscoveryRowKinds.GenreShortcuts)
            && await genreRows.GetRowAsync(userId, tab, ageGate, cancellationToken) is { } genreRow)
        {
            DiscoveryGenreRowService.Insert(rows, genreRow, kinds);
        }

        return rows;
    }

    private async Task<List<RowPlan>> PlanWatchedRowsAsync(Guid userId, MediaType? mediaType, CancellationToken cancellationToken)
    {
        var seeds = await seedProvider.GetSeedsAsync(userId, cancellationToken);
        if (seeds.Count == 0)
            return [];

        // Liked titles first, then the most recent: the provider orders seeds by recency.
        var seedIds = seeds
            .Select((seed, index) => (seed, index))
            .OrderByDescending(s => s.seed.Weight)
            .ThenBy(s => s.index)
            .Select(s => s.seed.MediaId)
            .ToList();

        var providerName = catalog.ProviderName;
        var medias = await context.Medias
            .AsNoTracking()
            .Where(m => seedIds.Contains(m.Id) && (m is Movie || m is Serie))
            .Select(m => new
            {
                m.Id,
                m.Title,
                IsShow = m is Serie,
                ExternalId = m.ExternalIds.Where(e => e.ProviderName == providerName).Select(e => e.Value).FirstOrDefault()
            })
            .ToListAsync(cancellationToken);
        var mediaById = medias.ToDictionary(m => m.Id);

        var plans = new List<RowPlan>();
        foreach (var seedId in seedIds)
        {
            if (plans.Count >= WatchedRows)
                break;

            if (!mediaById.TryGetValue(seedId, out var media) || media.ExternalId is null || string.IsNullOrWhiteSpace(media.Title))
                continue;

            // The provider recommends titles of the same kind: a tab starts from its own kind.
            if (mediaType is { } only && only != (media.IsShow ? MediaType.Serie : MediaType.Movie))
                continue;

            var titles = await catalog.GetRecommendationsAsync(
                media.IsShow ? MediaType.Serie : MediaType.Movie, media.ExternalId, cancellationToken);
            plans.Add(new RowPlan(DiscoveryRowKinds.BecauseYouWatched, media.Title, titles));
        }

        return plans;
    }

    private async Task<List<RowPlan>> PlanTasteRowsAsync(
        Guid userId, bool withPeople, bool withGenres, MediaType? mediaType, DiscoveryPreferencesDto chosen, CancellationToken cancellationToken)
    {
        var profile = await tasteProfileService.GetAsync(userId, cancellationToken);
        var liked = profile.Affinities
            .Where(a => a.Domain == TasteDomain.Video && a.Weight > 0)
            .OrderByDescending(a => a.Weight)
            .ToList();

        var plans = new List<RowPlan>();

        var people = liked
            .Where(a => a.Kind is TasteAffinityKind.Director or TasteAffinityKind.Actor && a.EntityId is not null)
            .DistinctBy(a => a.EntityId)
            .Take(withPeople ? PersonRows * 2 : 0)
            .ToList();
        if (people.Count > 0)
        {
            var personIds = people.Select(a => a.EntityId!.Value).ToList();
            var providerName = catalog.ProviderName;
            var externalIds = await context.ExternalIds
                .AsNoTracking()
                .Where(e => e.PersonId != null && personIds.Contains(e.PersonId.Value) && e.ProviderName == providerName)
                .Select(e => new { PersonId = e.PersonId!.Value, e.Value })
                .ToListAsync(cancellationToken);
            var externalIdByPerson = externalIds.GroupBy(e => e.PersonId).ToDictionary(g => g.Key, g => g.First().Value);

            foreach (var person in people)
            {
                if (plans.Count >= PersonRows)
                    break;

                if (!externalIdByPerson.TryGetValue(person.EntityId!.Value, out var externalId))
                    continue;

                // A person known for the other kind of title gives way to the next one.
                var titles = await catalog.GetPersonTitlesAsync(externalId, cancellationToken);
                if (titles.Count(t => mediaType is null || t.MediaType == mediaType) < MinRowSize)
                    continue;

                plans.Add(new RowPlan(DiscoveryRowKinds.MoreFromPerson, person.DisplayName, titles));
            }
        }

        foreach (var genre in liked.Where(a => a.Kind == TasteAffinityKind.Genre).Take(withGenres ? GenreRows : 0))
        {
            var titles = await catalog.GetGenreTitlesAsync(genre.DisplayName, chosen, mediaType, cancellationToken);
            plans.Add(new RowPlan(DiscoveryRowKinds.BecauseYouLike, genre.DisplayName, titles));
        }

        return plans;
    }

    private async Task<RowPlan?> PlanTraktRowAsync(Guid userId, MediaType? mediaType, CancellationToken cancellationToken)
    {
        // Trakt gives identifiers only: this row is for a provider whose identifiers it lists.
        if (!string.Equals(catalog.ProviderName, "tmdb", StringComparison.OrdinalIgnoreCase))
            return null;

        var recommendations = await traktReader.GetUserRecommendationsAsync(userId, cancellationToken);
        var wanted = recommendations
            .Where(r => !string.IsNullOrEmpty(r.Tmdb))
            .Where(r => mediaType is null || mediaType == (r.IsShow ? MediaType.Serie : MediaType.Movie))
            .Take(TraktTitles)
            .ToList();
        if (wanted.Count == 0)
            return null;

        var titles = new List<ExternalTitle>(wanted.Count);
        foreach (var recommendation in wanted)
        {
            var details = await catalog.GetDetailsAsync(
                recommendation.IsShow ? MediaType.Serie : MediaType.Movie, recommendation.Tmdb!, cancellationToken);
            if (details is not null)
                titles.Add(details.Title);
        }

        return new RowPlan(DiscoveryRowKinds.Trakt, null, titles);
    }

    // A row about a person, and what Trakt recommends, are about the account itself: the
    // languages it chose narrow the general suggestions only.
    private static bool IsNarrowedByLanguage(string kind) =>
        kind is DiscoveryRowKinds.BecauseYouWatched or DiscoveryRowKinds.BecauseYouLike
            or DiscoveryRowKinds.Trending or DiscoveryRowKinds.Upcoming;

    // A title whose language the provider did not give is kept.
    private static bool SpeaksOneOf(ExternalTitle title, List<string> languages) =>
        languages.Count == 0
        || string.IsNullOrEmpty(title.OriginalLanguage)
        || languages.Contains(title.OriginalLanguage.ToLowerInvariant());

    /// <summary>
    /// Orders the rows by the chosen order of their kinds. Personal kinds next to each other in
    /// that order (<see cref="DiscoveryRowKinds.IsPersonal"/>) form a run whose rows come in turn:
    /// the first row of each kind of the run, then the second of each, and so on. A general kind
    /// is a run of its own, so one between two personal kinds splits them.
    /// </summary>
    public static List<T> Arrange<T>(IEnumerable<T> rows, Func<T, string> kindOf, IReadOnlyList<string> kinds)
    {
        var runOf = new Dictionary<string, int>();
        var positionOf = new Dictionary<string, int>();
        var run = -1;
        for (var i = 0; i < kinds.Count; i++)
        {
            if (i == 0 || !DiscoveryRowKinds.IsPersonal(kinds[i]) || !DiscoveryRowKinds.IsPersonal(kinds[i - 1]))
                run++;
            runOf.TryAdd(kinds[i], run);
            positionOf.TryAdd(kinds[i], i);
        }

        // A kind the order does not name goes last.
        var result = new List<T>();
        foreach (var runRows in rows.GroupBy(r => runOf.GetValueOrDefault(kindOf(r), int.MaxValue)).OrderBy(g => g.Key))
        {
            var groups = runRows
                .GroupBy(kindOf)
                .OrderBy(g => positionOf.GetValueOrDefault(g.Key, int.MaxValue))
                .Select(g => g.ToList())
                .ToList();
            for (var i = 0; groups.Any(g => i < g.Count); i++)
                result.AddRange(groups.Where(g => i < g.Count).Select(g => g[i]));
        }

        return result;
    }

    private sealed record RowPlan(string Kind, string? Subject, IReadOnlyList<ExternalTitle> Titles);
}
