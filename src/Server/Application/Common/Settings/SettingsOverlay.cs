using System.Text.Json.Nodes;

namespace K7.Server.Application.Common.Settings;

/// <summary>
/// Settings stacked in layers (built-in values, server, account). A layer holds only the settings
/// it decides: the others show the layer below.
/// </summary>
public static class SettingsOverlay
{
    public static JsonObject Parse(string? json) =>
        string.IsNullOrWhiteSpace(json) ? [] : JsonNode.Parse(json) as JsonObject ?? [];

    /// <summary>The settings <paramref name="layer"/> decides, without the names this version does not know.</summary>
    public static IEnumerable<string> Decided(InheritedSettingsSection section, JsonObject layer) =>
        section.Properties
            .Where(p => layer.TryGetPropertyValue(p.Name, out var value) && (value is not null || !p.NullIsUnset))
            .Select(p => p.Name);

    /// <summary>Every setting of the section, each from the last layer that decides it.</summary>
    public static JsonObject Merge(InheritedSettingsSection section, params IEnumerable<JsonObject> layers)
    {
        var merged = section.BuiltIn();
        foreach (var layer in layers)
        {
            foreach (var name in Decided(section, layer))
                merged[name] = layer[name]?.DeepClone();
        }

        return section.Canonicalize(merged);
    }

    /// <summary>
    /// The layer of the account after a save. A setting in <paramref name="chosen"/> joins the
    /// layer whatever its value. One that is already there stays, with its new value. Nothing
    /// leaves the layer here: only an explicit "follow the server" removes a choice.
    /// </summary>
    public static JsonObject Record(
        InheritedSettingsSection section,
        JsonObject layer,
        JsonObject next,
        IEnumerable<string> chosen)
    {
        var names = section.WithLinked(Decided(section, layer).Concat(chosen));
        return Pick(section, next, names);
    }

    public static JsonObject Pick(InheritedSettingsSection section, JsonObject settings, IReadOnlySet<string> names)
    {
        var picked = new JsonObject();
        foreach (var property in section.Properties.Where(p => names.Contains(p.Name)))
            picked[property.Name] = settings[property.Name]?.DeepClone();

        return picked;
    }

    /// <summary>The settings that differ between two complete sets.</summary>
    public static IEnumerable<string> Changed(InheritedSettingsSection section, JsonObject before, JsonObject after) =>
        section.Properties
            .Where(p => !JsonNode.DeepEquals(before[p.Name], after[p.Name]))
            .Where(p => after[p.Name] is not null || !p.NullIsUnset)
            .Select(p => p.Name);
}
