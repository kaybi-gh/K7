using K7.Server.Application.Common.Interfaces;
using TMDbLib.Client;
using TMDbLib.Objects.Trending;

namespace K7.Server.Infrastructure.MediaProcessing.MetadataProvider;

/// <summary>Reads the movies and shows TMDb lists as trending this week.</summary>
internal sealed class TmdbTrendingProvider(TMDbClient client) : IExternalTrendingProvider
{
    // 20 titles per page: enough of them to find some in a personal catalog.
    private const int Pages = 5;

    public string ProviderName => "tmdb";

    public async Task<IReadOnlyList<ExternalTrendingItem>> GetTrendingAsync(CancellationToken cancellationToken = default)
    {
        var movies = new List<int>();
        var shows = new List<int>();
        for (var page = 1; page <= Pages; page++)
        {
            var moviePage = await client.GetTrendingMoviesAsync(TimeWindow.Week, page, cancellationToken: cancellationToken);
            movies.AddRange(moviePage?.Results?.Select(m => m.Id) ?? []);

            var showPage = await client.GetTrendingTvAsync(TimeWindow.Week, page, cancellationToken: cancellationToken);
            shows.AddRange(showPage?.Results?.Select(s => s.Id) ?? []);
        }

        // Movies and shows are two separate rankings: alternate them so neither comes last.
        var result = new List<ExternalTrendingItem>(movies.Count + shows.Count);
        for (var i = 0; i < Math.Max(movies.Count, shows.Count); i++)
        {
            if (i < movies.Count)
                result.Add(new ExternalTrendingItem(movies[i].ToString(System.Globalization.CultureInfo.InvariantCulture), IsShow: false));
            if (i < shows.Count)
                result.Add(new ExternalTrendingItem(shows[i].ToString(System.Globalization.CultureInfo.InvariantCulture), IsShow: true));
        }

        return result;
    }
}
