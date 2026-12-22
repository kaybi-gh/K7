using System.Text.Json.Nodes;

namespace K7.Shared.Dtos;

/// <summary>One setting that differs from the server, in a page an account made its own.</summary>
public sealed record SettingOverrideDetailDto
{
    /// <summary>Name of the setting in its page.</summary>
    public required string Name { get; init; }

    /// <summary>What the setting is limited to: a type of device, a kind of media. Empty when it applies everywhere.</summary>
    public IReadOnlyList<string> Scopes { get; init; } = [];

    /// <summary>A list for the settings that hold several values.</summary>
    public JsonNode? Value { get; init; }

    public JsonNode? Inherited { get; init; }

    /// <summary>Adds a setting to <paramref name="details"/> when both sides differ.</summary>
    public static void AddDifference(
        ICollection<SettingOverrideDetailDto> details,
        string name,
        JsonNode? value,
        JsonNode? inherited,
        IReadOnlyList<string>? scopes = null)
    {
        if (!JsonNode.DeepEquals(value, inherited))
            details.Add(new SettingOverrideDetailDto { Name = name, Value = value, Inherited = inherited, Scopes = scopes ?? [] });
    }

    public static JsonArray ListOf(IEnumerable<string> values) =>
        new([.. values.Select(value => (JsonNode?)JsonValue.Create(value))]);
}
