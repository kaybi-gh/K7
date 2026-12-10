using System.Globalization;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Metadatas;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using TMDbLib.Client;
using TMDbLib.Objects.Discover;
using TMDbLib.Objects.General;
using TMDbLib.Objects.Movies;
using TMDbLib.Objects.Search;
using TMDbLib.Objects.Trending;
using TMDbLib.Objects.TvShows;
using MediaType = K7.Server.Domain.Enums.MediaType;

namespace K7.Server.Infrastructure.MediaProcessing.MetadataProvider;

/// <summary>
/// Reads movies and shows at TMDb for the features that show titles the server does not have.
/// Lists come with a poster and a summary, so a carousel needs one call. The certification is
/// only on the details of a title.
/// </summary>
internal sealed class TmdbExternalCatalogProvider(TMDbClient client) : IExternalCatalogProvider
{
    private const string PosterSize = "w342";
    private const string BackdropSize = "w1280";
    private const string ProfileSize = "w185";
    private const string PortraitSize = "h632";
    private const int PersonTitleLimit = 40;
    private const int CastLimit = 20;
    private const string FallbackVideoLanguage = "en";

    // A title a handful of people rated can have a perfect average: it is left out of the
    // order by rating.
    private const int RatingSortMinVotes = 200;

    // The row of a genre an account likes: how many pages of the genre are read for each kind,
    // and the votes a title needs to be suggested there.
    private const int GenreRowPages = 3;
    private const int GenreRowMinVotes = 50;

    private static readonly string[] _selfParts = ["Self", "Himself", "Herself", "Themselves"];

    public string ProviderName => "tmdb";

    public async Task<ExternalTitleDetails?> GetDetailsAsync(
        MediaType mediaType, string externalId, string language, CancellationToken cancellationToken = default)
    {
        if (!int.TryParse(externalId, NumberStyles.None, CultureInfo.InvariantCulture, out var tmdbId))
            return null;

        await TmdbClientConfiguration.EnsureConfiguredAsync(client, cancellationToken);

        if (mediaType == MediaType.Serie)
        {
            var show = await client.GetTvShowAsync(
                tmdbId,
                language: language,
                extraMethods: TvShowMethods.ContentRatings | TvShowMethods.ExternalIds | TvShowMethods.Videos | TvShowMethods.Credits,
                cancellationToken: cancellationToken);
            if (show is null)
                return null;

            var showTitle = new ExternalTitle(
                MediaType.Serie,
                externalId,
                await ReadableShowNameAsync(tmdbId, show.Name, show.OriginalName, language, cancellationToken) ?? externalId,
                show.FirstAirDate?.Year,
                ImageUrl(PosterSize, show.PosterPath),
                ImageUrl(BackdropSize, show.BackdropPath),
                NullIfEmpty(show.Overview),
                show.VoteCount > 0 ? show.VoteAverage : null,
                show.Adult,
                NullIfEmpty(show.OriginalLanguage));

            return new ExternalTitleDetails(
                showTitle,
                GenreNames(show.Genres),
                ShowCertification(show.ContentRatings, language),
                show.EpisodeRunTime?.FirstOrDefault() is > 0 and var runtime ? runtime : null,
                NullIfEmpty(show.Tagline),
                TmdbLibCompat.FormatTvdbId(show.ExternalIds?.TvdbId),
                NullIfEmpty(show.ExternalIds?.ImdbId),
                await ShowTrailersAsync(tmdbId, show.Videos?.Results, cancellationToken),
                Credits: Credits(
                    (show.CreatedBy ?? []).Select(creator => (creator.Id, creator.Name, ExternalCreditJobs.Creator, creator.ProfilePath)),
                    (show.Credits?.Cast ?? []).OrderBy(role => role.Order).Select(role => (role.Id, role.Name, role.Character, role.ProfilePath))),
                Seasons: (show.Seasons ?? [])
                    .Where(season => season is not null)
                    .OrderBy(season => season.SeasonNumber)
                    .Select(season => new ExternalSeason(
                        season.SeasonNumber,
                        NullIfEmpty(season.Name),
                        season.EpisodeCount,
                        season.AirDate is { } airDate ? DateOnly.FromDateTime(airDate) : null,
                        ImageUrl(PosterSize, season.PosterPath)))
                    .ToList());
        }

        var movie = await client.GetMovieAsync(
            tmdbId,
            language,
            extraMethods: MovieMethods.ReleaseDates | MovieMethods.ExternalIds | MovieMethods.Videos | MovieMethods.Credits,
            cancellationToken: cancellationToken);
        if (movie is null)
            return null;

        var movieTitle = new ExternalTitle(
            MediaType.Movie,
            externalId,
            await ReadableMovieTitleAsync(tmdbId, movie.Title, movie.OriginalTitle, language, cancellationToken) ?? externalId,
            movie.ReleaseDate?.Year,
            ImageUrl(PosterSize, movie.PosterPath),
            ImageUrl(BackdropSize, movie.BackdropPath),
            NullIfEmpty(movie.Overview),
            movie.VoteCount > 0 ? movie.VoteAverage : null,
            movie.Adult,
            NullIfEmpty(movie.OriginalLanguage));

        return new ExternalTitleDetails(
            movieTitle,
            GenreNames(movie.Genres),
            MovieCertification(movie.ReleaseDates, language),
            movie.Runtime is > 0 ? movie.Runtime : null,
            NullIfEmpty(movie.Tagline),
            TvdbId: null,
            NullIfEmpty(movie.ImdbId),
            await MovieTrailersAsync(tmdbId, movie.Videos?.Results, cancellationToken),
            Credits: Credits(
                (movie.Credits?.Crew ?? [])
                    .Where(job => string.Equals(job.Job, "Director", StringComparison.OrdinalIgnoreCase))
                    .Select(job => (job.Id, job.Name, ExternalCreditJobs.Director, job.ProfilePath)),
                (movie.Credits?.Cast ?? []).OrderBy(role => role.Order).Select(role => (role.Id, role.Name, role.Character, role.ProfilePath))));
    }

    // Those behind the camera first, then the cast in the order of the credits. Someone who
    // directs and plays is listed once, behind the camera.
    private List<ExternalCredit> Credits(
        IEnumerable<(int Id, string? Name, string Job, string? ProfilePath)> makers,
        IEnumerable<(int Id, string? Name, string? Character, string? ProfilePath)> cast) =>
        [
            .. makers
                .Select(maker => (maker.Id, maker.Name, Character: (string?)null, Job: (string?)maker.Job, maker.ProfilePath))
                .Concat(cast.Take(CastLimit).Select(role => (role.Id, role.Name, role.Character, Job: (string?)null, role.ProfilePath)))
                .Where(credit => !string.IsNullOrWhiteSpace(credit.Name))
                .DistinctBy(credit => credit.Id)
                .Select(credit => new ExternalCredit(
                    credit.Id.ToString(CultureInfo.InvariantCulture),
                    credit.Name!,
                    NullIfEmpty(credit.Character),
                    credit.Job,
                    ImageUrl(ProfileSize, credit.ProfilePath)))
        ];

    public async Task<ExternalPerson?> GetPersonAsync(
        string personExternalId, string language, CancellationToken cancellationToken = default)
    {
        if (!int.TryParse(personExternalId, NumberStyles.None, CultureInfo.InvariantCulture, out var personId))
            return null;

        await TmdbClientConfiguration.EnsureConfiguredAsync(client, cancellationToken);

        var person = await client.GetPersonAsync(personId, language, cancellationToken: cancellationToken);
        if (person is null || string.IsNullOrWhiteSpace(person.Name))
            return null;

        // Few biographies are written in every language: the English one stands in.
        var biography = NullIfEmpty(person.Biography);
        if (biography is null && !language.StartsWith(FallbackVideoLanguage, StringComparison.OrdinalIgnoreCase))
        {
            var fallback = await client.GetPersonAsync(personId, FallbackVideoLanguage, cancellationToken: cancellationToken);
            biography = NullIfEmpty(fallback?.Biography);
        }

        return new ExternalPerson(
            personExternalId,
            person.Name,
            ImageUrl(PortraitSize, person.ProfilePath),
            biography,
            person.Birthday is { } birthday ? DateOnly.FromDateTime(birthday) : null,
            person.Deathday is { } deathday ? DateOnly.FromDateTime(deathday) : null,
            NullIfEmpty(person.PlaceOfBirth),
            person.Adult);
    }

    // Videos come in the language of the request. Many titles only have trailers in English:
    // they are read again in English when the first answer has none.
    private async Task<IReadOnlyList<TrailerInfo>> MovieTrailersAsync(
        int tmdbId, IEnumerable<Video>? videos, CancellationToken cancellationToken)
    {
        var trailers = TmdbLibCompat.MapYoutubeTrailers(videos);
        if (trailers.Count > 0)
            return trailers;

        var fallback = await client.GetMovieVideosAsync(tmdbId, FallbackVideoLanguage, cancellationToken);
        return TmdbLibCompat.MapYoutubeTrailers(fallback?.Results);
    }

    private async Task<IReadOnlyList<TrailerInfo>> ShowTrailersAsync(
        int tmdbId, IEnumerable<Video>? videos, CancellationToken cancellationToken)
    {
        var trailers = TmdbLibCompat.MapYoutubeTrailers(videos);
        if (trailers.Count > 0)
            return trailers;

        var fallback = await client.GetTvShowVideosAsync(tmdbId, FallbackVideoLanguage, cancellationToken);
        return TmdbLibCompat.MapYoutubeTrailers(fallback?.Results);
    }

    public Task<IReadOnlyList<ExternalTitle>> GetRecommendationsAsync(
        MediaType mediaType, string externalId, string language, CancellationToken cancellationToken = default) =>
        WithReadableTitlesAsync(language, asked => ReadRecommendationsAsync(mediaType, externalId, asked, cancellationToken));

    private async Task<IReadOnlyList<ExternalTitle>> ReadRecommendationsAsync(
        MediaType mediaType, string externalId, string language, CancellationToken cancellationToken)
    {
        if (!int.TryParse(externalId, NumberStyles.None, CultureInfo.InvariantCulture, out var tmdbId))
            return [];

        await TmdbClientConfiguration.EnsureConfiguredAsync(client, cancellationToken);

        if (mediaType == MediaType.Serie)
        {
            var shows = await client.GetTvShowRecommendationsAsync(tmdbId, language, cancellationToken: cancellationToken);
            return (shows?.Results ?? []).Select(Map).ToList();
        }

        var movies = await client.GetMovieRecommendationsAsync(tmdbId, language, cancellationToken: cancellationToken);
        return (movies?.Results ?? []).Select(Map).ToList();
    }

    public Task<IReadOnlyList<ExternalTitle>> GetTrendingAsync(string language, CancellationToken cancellationToken = default) =>
        WithReadableTitlesAsync(language, asked => ReadTrendingAsync(asked, cancellationToken));

    private async Task<IReadOnlyList<ExternalTitle>> ReadTrendingAsync(string language, CancellationToken cancellationToken)
    {
        await TmdbClientConfiguration.EnsureConfiguredAsync(client, cancellationToken);

        var movies = await client.GetTrendingMoviesAsync(TimeWindow.Week, language: language, cancellationToken: cancellationToken);
        var shows = await client.GetTrendingTvAsync(TimeWindow.Week, language: language, cancellationToken: cancellationToken);

        // Movies and shows are two separate rankings: alternate them so neither comes last.
        return Interleave(
            (movies?.Results ?? []).Select(Map).ToList(),
            (shows?.Results ?? []).Select(Map).ToList());
    }

    public Task<IReadOnlyList<ExternalTitle>> SearchAsync(string query, string language, CancellationToken cancellationToken = default) =>
        WithReadableTitlesAsync(language, asked => ReadSearchAsync(query, asked, cancellationToken));

    private async Task<IReadOnlyList<ExternalTitle>> ReadSearchAsync(string query, string language, CancellationToken cancellationToken)
    {
        await TmdbClientConfiguration.EnsureConfiguredAsync(client, cancellationToken);

        var movies = await client.SearchMovieAsync(query, language, cancellationToken: cancellationToken);
        var shows = await client.SearchTvShowAsync(query, language, cancellationToken: cancellationToken);

        return (movies?.Results ?? []).Select(m => (Title: Map(m), m.Popularity))
            .Concat((shows?.Results ?? []).Select(s => (Title: Map(s), s.Popularity)))
            .OrderByDescending(x => x.Popularity)
            .Select(x => x.Title)
            .ToList();
    }

    public Task<IReadOnlyList<ExternalTitle>> GetPersonTitlesAsync(
        string personExternalId, string language, CancellationToken cancellationToken = default) =>
        WithReadableTitlesAsync(language, asked => ReadPersonTitlesAsync(personExternalId, asked, cancellationToken));

    private async Task<IReadOnlyList<ExternalTitle>> ReadPersonTitlesAsync(
        string personExternalId, string language, CancellationToken cancellationToken)
    {
        if (!int.TryParse(personExternalId, NumberStyles.None, CultureInfo.InvariantCulture, out var personId))
            return [];

        await TmdbClientConfiguration.EnsureConfiguredAsync(client, cancellationToken);

        var movieCredits = await client.GetPersonMovieCreditsAsync(personId, language, cancellationToken);
        var showCredits = await client.GetPersonTvCreditsAsync(personId, language, cancellationToken);

        var titles = new List<(ExternalTitle Title, double Popularity)>();
        foreach (var role in movieCredits?.Cast ?? [])
        {
            titles.Add((new ExternalTitle(
                MediaType.Movie,
                role.Id.ToString(CultureInfo.InvariantCulture),
                FirstNonEmpty(role.Title, role.OriginalTitle) ?? string.Empty,
                role.ReleaseDate?.Year,
                ImageUrl(PosterSize, role.PosterPath),
                ImageUrl(BackdropSize, role.BackdropPath),
                NullIfEmpty(role.Overview),
                role.VoteCount > 0 ? role.VoteAverage : null,
                role.Adult), role.Popularity));
        }

        foreach (var job in movieCredits?.Crew ?? [])
        {
            if (!string.Equals(job.Job, "Director", StringComparison.OrdinalIgnoreCase))
                continue;

            titles.Add((new ExternalTitle(
                MediaType.Movie,
                job.Id.ToString(CultureInfo.InvariantCulture),
                FirstNonEmpty(job.Title, job.OriginalTitle) ?? string.Empty,
                job.ReleaseDate?.Year,
                ImageUrl(PosterSize, job.PosterPath),
                BackdropUrl: null,
                Overview: null,
                Rating: null,
                job.Adult), job.Popularity));
        }

        foreach (var role in showCredits?.Cast ?? [])
        {
            // Talk shows and ceremonies are watched a lot and would come before the work of
            // the person: a show they only visit as themselves is not one of theirs.
            if (IsAppearanceAsSelf(role.Character))
                continue;

            titles.Add((new ExternalTitle(
                MediaType.Serie,
                role.Id.ToString(CultureInfo.InvariantCulture),
                FirstNonEmpty(role.Name, role.OriginalName) ?? string.Empty,
                role.FirstAirDate?.Year,
                ImageUrl(PosterSize, role.PosterPath),
                BackdropUrl: null,
                Overview: null,
                Rating: null), role.Popularity));
        }

        // A person can have several roles on one title.
        return titles
            .Where(t => t.Title.Title.Length > 0)
            .OrderByDescending(t => t.Popularity)
            .Select(t => t.Title)
            .DistinctBy(t => (t.MediaType, t.ExternalId))
            .Take(PersonTitleLimit)
            .ToList();
    }

    /// <summary>
    /// True for a part the provider names after the person themselves ("Self", "Self - Guest",
    /// "Himself", "Herself (archive footage)"), or does not name at all.
    /// </summary>
    internal static bool IsAppearanceAsSelf(string? character)
    {
        if (string.IsNullOrWhiteSpace(character))
            return true;

        var part = character.TrimStart();
        return _selfParts.Any(self =>
            part.StartsWith(self, StringComparison.OrdinalIgnoreCase)
            && (part.Length == self.Length || !char.IsLetter(part[self.Length])));
    }

    public Task<IReadOnlyList<ExternalTitle>> GetGenreTitlesAsync(
        string genreName,
        MediaType? mediaType,
        IReadOnlyList<string> originalLanguages,
        string language,
        CancellationToken cancellationToken = default) =>
        WithReadableTitlesAsync(
            language, asked => ReadGenreTitlesAsync(genreName, mediaType, originalLanguages, language, asked, cancellationToken));

    // The genre is looked up by its name in the language of the account, whatever language
    // the titles are read in. Several pages are read, of the kind and the languages asked: most
    // of the first titles of a genre are on the server already, or in a row above.
    private async Task<IReadOnlyList<ExternalTitle>> ReadGenreTitlesAsync(
        string genreName,
        MediaType? mediaType,
        IReadOnlyList<string> originalLanguages,
        string genreLanguage,
        string language,
        CancellationToken cancellationToken)
    {
        await TmdbClientConfiguration.EnsureConfiguredAsync(client, cancellationToken);

        // The provider reads several languages as "one of them" when a bar separates them.
        var languages = originalLanguages.Count > 0 ? string.Join('|', originalLanguages) : null;

        var movies = new List<ExternalTitle>();
        if (mediaType is null or MediaType.Movie
            && await FindGenreIdAsync(genreName, genreLanguage, movie: true, cancellationToken) is { } movieGenre)
        {
            for (var number = 1; number <= GenreRowPages; number++)
            {
                var query = client.DiscoverMoviesAsync()
                    .IncludeWithAllOfGenre([movieGenre])
                    .WhereVoteCountIsAtLeast(GenreRowMinVotes);
                if (languages is not null)
                    query = query.WhereOriginalLanguageIs(languages);

                var page = await query.Query(language, number, cancellationToken);
                movies.AddRange((page?.Results ?? []).Select(Map));
                if (page is null || page.Page >= page.TotalPages)
                    break;
            }
        }

        var shows = new List<ExternalTitle>();
        if (mediaType is null or MediaType.Serie
            && await FindGenreIdAsync(genreName, genreLanguage, movie: false, cancellationToken) is { } showGenre)
        {
            for (var number = 1; number <= GenreRowPages; number++)
            {
                var query = client.DiscoverTvShowsAsync()
                    .WhereGenresInclude([showGenre])
                    .WhereVoteCountIsAtLeast(GenreRowMinVotes);
                if (languages is not null)
                    query = query.WhereOriginalLanguageIs(languages);

                var page = await query.Query(language, number, cancellationToken);
                shows.AddRange((page?.Results ?? []).Select(Map));
                if (page is null || page.Page >= page.TotalPages)
                    break;
            }
        }

        return Interleave(movies, shows);
    }

    public async Task<ExternalTitlePage> BrowseAsync(
        ExternalBrowseRequest request, ExternalBrowseScope scope, string language, CancellationToken cancellationToken = default)
    {
        ExternalTitlePage? page = null;
        var titles = await WithReadableTitlesAsync(language, async asked =>
        {
            var read = await ReadBrowseAsync(request, scope, asked, cancellationToken);
            page ??= read;
            return read.Titles;
        });

        return page is null ? ExternalTitlePage.Empty : page with { Titles = titles };
    }

    private async Task<ExternalTitlePage> ReadBrowseAsync(
        ExternalBrowseRequest request, ExternalBrowseScope scope, string language, CancellationToken cancellationToken)
    {
        await TmdbClientConfiguration.EnsureConfiguredAsync(client, cancellationToken);

        int? genreId = null;
        if (!string.IsNullOrWhiteSpace(request.GenreId))
        {
            // A genre that is not one of the provider matches nothing, rather than everything.
            if (!int.TryParse(request.GenreId, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
                return ExternalTitlePage.Empty;

            genreId = parsed;
        }

        var day = scope.Today.ToDateTime(TimeOnly.MinValue);

        // The provider reads several languages as "one of them" when a bar separates them.
        var languages = scope.OriginalLanguages.Count > 0 ? string.Join('|', scope.OriginalLanguages) : null;

        if (request.MediaType == MediaType.Serie)
        {
            var shows = client.DiscoverTvShowsAsync().OrderBy(ShowSort(request));
            if (genreId is { } showGenre)
                shows = shows.WhereGenresInclude([showGenre]);
            if (request.Year is { } showYear)
                shows = shows.WhereFirstAirDateIsInYear(showYear);
            if (request.Period == ExternalBrowsePeriod.Upcoming)
                shows = shows.WhereFirstAirDateIsAfter(day);
            else if (request.Period == ExternalBrowsePeriod.Released)
                shows = shows.WhereFirstAirDateIsBefore(day);
            if (request.Sort == ExternalBrowseSort.Rating)
                shows = shows.WhereVoteCountIsAtLeast(RatingSortMinVotes);
            if (languages is not null)
                shows = shows.WhereOriginalLanguageIs(languages);

            var showPage = await shows.Query(language, request.Page, cancellationToken);
            return new ExternalTitlePage(
                (showPage?.Results ?? []).Select(Map).ToList(),
                showPage is not null && showPage.Page < showPage.TotalPages);
        }

        var movies = client.DiscoverMoviesAsync().OrderBy(MovieSort(request));
        if (genreId is { } movieGenre)
            movies = movies.IncludeWithAllOfGenre([movieGenre]);
        if (request.Year is { } movieYear)
            movies = movies.WherePrimaryReleaseIsInYear(movieYear);
        if (request.Period != ExternalBrowsePeriod.Any && scope.Region is { } region)
        {
            // With a country, the date that counts is the release there, not the first one anywhere.
            movies = movies.WhereReleaseDateIsInRegion(region);
            movies = request.Period == ExternalBrowsePeriod.Upcoming
                ? movies.WhereReleaseDateIsAfter(day)
                : movies.WhereReleaseDateIsBefore(day);
        }
        else if (request.Period == ExternalBrowsePeriod.Upcoming)
        {
            movies = movies.WherePrimaryReleaseDateIsAfter(day);
        }
        else if (request.Period == ExternalBrowsePeriod.Released)
        {
            movies = movies.WherePrimaryReleaseDateIsBefore(day);
        }

        if (request.Sort == ExternalBrowseSort.Rating)
            movies = movies.WhereVoteCountIsAtLeast(RatingSortMinVotes);
        if (languages is not null)
            movies = movies.WhereOriginalLanguageIs(languages);

        var moviePage = await movies.Query(language, request.Page, cancellationToken);
        return new ExternalTitlePage(
            (moviePage?.Results ?? []).Select(Map).ToList(),
            moviePage is not null && moviePage.Page < moviePage.TotalPages);
    }

    public async Task<IReadOnlyList<ExternalGenre>> GetGenresAsync(
        MediaType mediaType, string language, CancellationToken cancellationToken = default)
    {
        await TmdbClientConfiguration.EnsureConfiguredAsync(client, cancellationToken);

        var genres = mediaType == MediaType.Serie
            ? await client.GetTvGenresAsync(language, cancellationToken)
            : await client.GetMovieGenresAsync(language, cancellationToken);

        return (genres ?? [])
            .Where(g => !string.IsNullOrWhiteSpace(g.Name))
            .Select(g => new ExternalGenre(g.Id.ToString(CultureInfo.InvariantCulture), g.Name!))
            .ToList();
    }

    private static DiscoverMovieSortBy MovieSort(ExternalBrowseRequest request) => (request.Sort, request.Descending) switch
    {
        (ExternalBrowseSort.Rating, true) => DiscoverMovieSortBy.VoteAverageDesc,
        (ExternalBrowseSort.Rating, false) => DiscoverMovieSortBy.VoteAverage,
        (ExternalBrowseSort.ReleaseDate, true) => DiscoverMovieSortBy.PrimaryReleaseDateDesc,
        (ExternalBrowseSort.ReleaseDate, false) => DiscoverMovieSortBy.PrimaryReleaseDate,
        (_, false) => DiscoverMovieSortBy.Popularity,
        _ => DiscoverMovieSortBy.PopularityDesc
    };

    private static DiscoverTvShowSortBy ShowSort(ExternalBrowseRequest request) => (request.Sort, request.Descending) switch
    {
        (ExternalBrowseSort.Rating, true) => DiscoverTvShowSortBy.VoteAverageDesc,
        (ExternalBrowseSort.Rating, false) => DiscoverTvShowSortBy.VoteAverage,
        (ExternalBrowseSort.ReleaseDate, true) => DiscoverTvShowSortBy.FirstAirDateDesc,
        (ExternalBrowseSort.ReleaseDate, false) => DiscoverTvShowSortBy.FirstAirDate,
        (_, false) => DiscoverTvShowSortBy.Popularity,
        _ => DiscoverTvShowSortBy.PopularityDesc
    };

    // The catalog stores a genre under the name the provider gave in the language of the
    // library: it is looked up in the requested language first, then in English.
    private async Task<int?> FindGenreIdAsync(string genreName, string language, bool movie, CancellationToken cancellationToken)
    {
        foreach (var candidate in new[] { language, "en" }.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var genres = movie
                ? await client.GetMovieGenresAsync(candidate, cancellationToken)
                : await client.GetTvGenresAsync(candidate, cancellationToken);

            var match = genres?.FirstOrDefault(g => string.Equals(g.Name, genreName, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
                return match.Id;
        }

        return null;
    }

    // The provider gives the original title when it has none in the language asked. One in
    // Japanese or Korean cannot be read by someone who asked for French: the English title
    // stands in, the way English trailers and biographies do. The list is read a second time
    // in English, once, and only when a title needs it.
    internal static async Task<IReadOnlyList<ExternalTitle>> WithReadableTitlesAsync(
        string language, Func<string, Task<IReadOnlyList<ExternalTitle>>> read)
    {
        var titles = await read(language);
        if (!ExternalTitleScripts.StandsInFor(language) || !titles.Any(t => ExternalTitleScripts.IsUnreadable(t.Title)))
            return titles;

        IReadOnlyList<ExternalTitle> english;
        try
        {
            english = await read(FallbackVideoLanguage);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The list in the language asked is already there: it is shown as it came.
            return titles;
        }

        var names = english
            .Where(t => t.Title.Length > 0 && !ExternalTitleScripts.IsUnreadable(t.Title))
            .DistinctBy(t => (t.MediaType, t.ExternalId))
            .ToDictionary(t => (t.MediaType, t.ExternalId));

        return titles
            .Select(t => ExternalTitleScripts.IsUnreadable(t.Title) && names.TryGetValue((t.MediaType, t.ExternalId), out var name)
                ? t with { Title = name.Title, Overview = t.Overview ?? name.Overview }
                : t)
            .ToList();
    }

    private async Task<string?> ReadableShowNameAsync(
        int tmdbId, string? name, string? originalName, string language, CancellationToken cancellationToken)
    {
        var title = FirstNonEmpty(name, originalName);
        if (title is null || !ExternalTitleScripts.StandsInFor(language) || !ExternalTitleScripts.IsUnreadable(title))
            return title;

        try
        {
            var english = (await client.GetTvShowAsync(tmdbId, language: FallbackVideoLanguage, cancellationToken: cancellationToken))?.Name;
            return string.IsNullOrWhiteSpace(english) || ExternalTitleScripts.IsUnreadable(english) ? title : english;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return title;
        }
    }

    private async Task<string?> ReadableMovieTitleAsync(
        int tmdbId, string? name, string? originalName, string language, CancellationToken cancellationToken)
    {
        var title = FirstNonEmpty(name, originalName);
        if (title is null || !ExternalTitleScripts.StandsInFor(language) || !ExternalTitleScripts.IsUnreadable(title))
            return title;

        try
        {
            var english = (await client.GetMovieAsync(tmdbId, FallbackVideoLanguage, cancellationToken: cancellationToken))?.Title;
            return string.IsNullOrWhiteSpace(english) || ExternalTitleScripts.IsUnreadable(english) ? title : english;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return title;
        }
    }

    private ExternalTitle Map(SearchMovie movie) =>
        new(
            MediaType.Movie,
            movie.Id.ToString(CultureInfo.InvariantCulture),
            FirstNonEmpty(movie.Title, movie.OriginalTitle) ?? string.Empty,
            movie.ReleaseDate?.Year,
            ImageUrl(PosterSize, movie.PosterPath),
            ImageUrl(BackdropSize, movie.BackdropPath),
            NullIfEmpty(movie.Overview),
            movie.VoteCount > 0 ? movie.VoteAverage : null,
            movie.Adult,
            NullIfEmpty(movie.OriginalLanguage));

    private ExternalTitle Map(SearchTv show) =>
        new(
            MediaType.Serie,
            show.Id.ToString(CultureInfo.InvariantCulture),
            FirstNonEmpty(show.Name, show.OriginalName) ?? string.Empty,
            show.FirstAirDate?.Year,
            ImageUrl(PosterSize, show.PosterPath),
            ImageUrl(BackdropSize, show.BackdropPath),
            NullIfEmpty(show.Overview),
            show.VoteCount > 0 ? show.VoteAverage : null,
            OriginalLanguage: NullIfEmpty(show.OriginalLanguage));

    private string? ImageUrl(string size, string? path) =>
        string.IsNullOrEmpty(path) ? null : client.GetImageUrl(size, path, true)?.ToString();

    private static List<ExternalTitle> Interleave(List<ExternalTitle> first, List<ExternalTitle> second)
    {
        var result = new List<ExternalTitle>(first.Count + second.Count);
        for (var i = 0; i < Math.Max(first.Count, second.Count); i++)
        {
            if (i < first.Count)
                result.Add(first[i]);
            if (i < second.Count)
                result.Add(second[i]);
        }

        return result;
    }

    private static List<string> GenreNames(IEnumerable<Genre>? genres) =>
        [.. TmdbLibCompat.NonEmptyNames(genres?.Select(g => g.Name))];

    private static string? MovieCertification(ResultContainer<ReleaseDatesContainer>? releaseDates, string language)
    {
        if (releaseDates?.Results is null)
            return null;

        foreach (var iso in Countries(language))
        {
            var certification = releaseDates.Results
                .FirstOrDefault(r => string.Equals(r.Iso_3166_1, iso, StringComparison.OrdinalIgnoreCase))
                ?.ReleaseDates?
                .Select(r => r.Certification)
                .FirstOrDefault(c => !string.IsNullOrWhiteSpace(c));
            if (certification is not null)
                return certification;
        }

        return null;
    }

    private static string? ShowCertification(ResultContainer<ContentRating>? contentRatings, string language)
    {
        if (contentRatings?.Results is null)
            return null;

        foreach (var iso in Countries(language))
        {
            var rating = contentRatings.Results
                .FirstOrDefault(r => string.Equals(r.Iso_3166_1, iso, StringComparison.OrdinalIgnoreCase))
                ?.Rating;
            if (!string.IsNullOrWhiteSpace(rating))
                return rating;
        }

        return null;
    }

    // The country of the language first, then the United States. A certification of any other
    // country is not read: its scale may not be known to the age restriction.
    internal static string[] Countries(string language)
    {
        var parts = language.Split('-', '_');
        var spoken = parts[0].ToLowerInvariant();

        // "pt-BR" names its country. A language alone has the country it is mostly spoken in,
        // which is rarely spelled like it: "ja" is Japan (JP), "en" is not a country at all.
        var country = parts.Length > 1 && parts[^1].Length == 2
            ? parts[^1].ToUpperInvariant()
            : spoken switch
            {
                "en" => "US",
                "ja" => "JP",
                "ko" => "KR",
                "zh" => "CN",
                "sv" => "SE",
                "da" => "DK",
                "nb" or "no" => "NO",
                "cs" => "CZ",
                "el" => "GR",
                "he" => "IL",
                "hi" => "IN",
                "uk" => "UA",
                "et" => "EE",
                "sl" => "SI",
                "sr" => "RS",
                "vi" => "VN",
                "fa" => "IR",
                "ar" => "SA",
                "ca" => "ES",
                _ => spoken.ToUpperInvariant()
            };
        return [.. new[] { country, "US" }.Distinct()];
    }

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

    private static string? NullIfEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;
}
