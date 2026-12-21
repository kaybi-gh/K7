using System.Text.Json;
using System.Text.Json.Nodes;
using K7.Shared.Dtos;
using K7.Shared.Json;

namespace K7.Shared.Helpers;

/// <summary>
/// Names what changed in a settings form since it was loaded, so a save records the choices of
/// the account and not the defaults it was only shown.
/// </summary>
public static class SettingsPatchBuilder
{
    public static SettingsPatchDto Create<T>(T saved, T current)
        where T : class
    {
        var before = ToJson(saved);
        var after = ToJson(current);
        var values = new JsonObject();

        foreach (var (name, value) in after)
        {
            if (!before.TryGetPropertyValue(name, out var previous) || !JsonNode.DeepEquals(previous, value))
                values[name] = value?.DeepClone();
        }

        // Nulls are left out of the JSON: a setting that disappeared was cleared.
        foreach (var (name, _) in before)
        {
            if (!after.ContainsKey(name))
                values[name] = null;
        }

        return new SettingsPatchDto { Values = values };
    }

    private static JsonObject ToJson<T>(T settings) =>
        JsonSerializer.SerializeToNode(settings, K7JsonContext.Default.Options.TypeInfo<T>())!.AsObject();
}
