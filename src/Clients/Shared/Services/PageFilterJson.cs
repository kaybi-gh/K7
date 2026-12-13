using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace K7.Clients.Shared.Services;

/// <summary>
/// JSON of the page filters. The metadata comes from a context with the page filter options
/// (camelCase, case-insensitive reads, enums as strings): <see cref="Serialization.PageFilterJsonContext"/>
/// or the one of the UI project.
/// </summary>
public static class PageFilterJson
{
    public static string Serialize<T>(T value, JsonTypeInfo<T> typeInfo) => JsonSerializer.Serialize(value, typeInfo);

    public static T? Deserialize<T>(string? json, JsonTypeInfo<T> typeInfo) where T : class =>
        string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize(json, typeInfo);
}
