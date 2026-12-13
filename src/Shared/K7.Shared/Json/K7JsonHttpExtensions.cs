using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace K7.Shared.Json;

/// <summary>
/// HTTP JSON calls that take their metadata from the source-generated options
/// (<see cref="K7JsonContext"/>) instead of reflection, so the clients run under NativeAOT.
/// Same call shape as the System.Net.Http.Json extensions. A type missing from the
/// context throws <see cref="NotSupportedException"/> at the call.
/// </summary>
public static class K7JsonHttpExtensions
{
    public static Task<T?> GetFromK7JsonAsync<T>(
        this HttpClient client,
        string? requestUri,
        JsonSerializerOptions options,
        CancellationToken cancellationToken = default) =>
        client.GetFromJsonAsync(requestUri, options.TypeInfo<T>(), cancellationToken);

    public static Task<T?> GetFromK7JsonAsync<T>(
        this HttpClient client,
        Uri? requestUri,
        JsonSerializerOptions options,
        CancellationToken cancellationToken = default) =>
        client.GetFromJsonAsync(requestUri, options.TypeInfo<T>(), cancellationToken);

    public static Task<T?> GetFromK7JsonAsync<T>(
        this HttpClient client,
        string? requestUri,
        CancellationToken cancellationToken = default) =>
        client.GetFromJsonAsync(requestUri, K7JsonContext.Default.Options.TypeInfo<T>(), cancellationToken);

    public static Task<HttpResponseMessage> PostAsK7JsonAsync<T>(
        this HttpClient client,
        string? requestUri,
        T value,
        JsonSerializerOptions options,
        CancellationToken cancellationToken = default) =>
        client.PostAsJsonAsync(requestUri, value, options.TypeInfo<T>(), cancellationToken);

    public static Task<HttpResponseMessage> PostAsK7JsonAsync<T>(
        this HttpClient client,
        string? requestUri,
        T value,
        CancellationToken cancellationToken = default) =>
        client.PostAsJsonAsync(requestUri, value, K7JsonContext.Default.Options.TypeInfo<T>(), cancellationToken);

    public static Task<HttpResponseMessage> PutAsK7JsonAsync<T>(
        this HttpClient client,
        string? requestUri,
        T value,
        JsonSerializerOptions options,
        CancellationToken cancellationToken = default) =>
        client.PutAsJsonAsync(requestUri, value, options.TypeInfo<T>(), cancellationToken);

    public static Task<HttpResponseMessage> PutAsK7JsonAsync<T>(
        this HttpClient client,
        string? requestUri,
        T value,
        CancellationToken cancellationToken = default) =>
        client.PutAsJsonAsync(requestUri, value, K7JsonContext.Default.Options.TypeInfo<T>(), cancellationToken);

    public static Task<T?> ReadFromK7JsonAsync<T>(
        this HttpContent content,
        JsonSerializerOptions options,
        CancellationToken cancellationToken = default) =>
        content.ReadFromJsonAsync(options.TypeInfo<T>(), cancellationToken);

    public static Task<T?> ReadFromK7JsonAsync<T>(
        this HttpContent content,
        CancellationToken cancellationToken = default) =>
        content.ReadFromJsonAsync(K7JsonContext.Default.Options.TypeInfo<T>(), cancellationToken);

    public static JsonContent ToK7JsonContent<T>(this T value, JsonSerializerOptions? options = null) =>
        JsonContent.Create(value, (options ?? K7JsonContext.Default.Options).TypeInfo<T>());

    /// <summary>Metadata of <typeparamref name="T"/> from the resolver of <paramref name="options"/>.</summary>
    public static JsonTypeInfo<T> TypeInfo<T>(this JsonSerializerOptions options) =>
        (JsonTypeInfo<T>)options.GetTypeInfo(typeof(T));
}
