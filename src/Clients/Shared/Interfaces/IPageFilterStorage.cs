using System.Text.Json.Serialization.Metadata;

namespace K7.Clients.Shared.Interfaces;

/// <summary>
/// Filters of a page kept per user. <c>typeInfo</c> comes from a context with the page filter
/// options (<see cref="K7.Clients.Shared.Serialization.PageFilterJsonContext"/> or the one of the UI).
/// </summary>
public interface IPageFilterStorage
{
    Task<T?> LoadAsync<T>(string key, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken = default) where T : class;

    Task SaveAsync<T>(string key, T value, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken = default) where T : class;

    Task ClearAsync(string key, CancellationToken cancellationToken = default);
}
