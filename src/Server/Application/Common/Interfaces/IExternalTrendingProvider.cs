namespace K7.Server.Application.Common.Interfaces;

/// <summary>A movie or a show an external service lists as trending, by its id at that service.</summary>
public sealed record ExternalTrendingItem(string ExternalId, bool IsShow);

/// <summary>An external service that knows what is watched the most right now, worldwide.</summary>
public interface IExternalTrendingProvider
{
    /// <summary>Name of the provider as stored on external ids, such as "tmdb".</summary>
    string ProviderName { get; }

    /// <summary>Returns the trending movies and shows of the week, most watched first.</summary>
    Task<IReadOnlyList<ExternalTrendingItem>> GetTrendingAsync(CancellationToken cancellationToken = default);
}
