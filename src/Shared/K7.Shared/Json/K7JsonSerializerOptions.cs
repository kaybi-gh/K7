using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace K7.Shared.Json;

/// <summary>
/// Reflection-based options of the server. The clients use <see cref="K7JsonContext"/>, which
/// carries the same settings without dynamic code.
/// </summary>
public static class K7JsonSerializerOptions
{
    private const string DynamicCodeMessage =
        "JsonStringEnumConverter builds its converters at run time. Use K7JsonContext under NativeAOT.";

    [RequiresDynamicCode(DynamicCodeMessage)]
    public static JsonSerializerOptions CreateDefault()
    {
        var options = new JsonSerializerOptions();
        Configure(options);
        return options;
    }

    [RequiresDynamicCode(DynamicCodeMessage)]
    public static void Configure(JsonSerializerOptions options)
    {
        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        options.ReferenceHandler = ReferenceHandler.IgnoreCycles;
        options.PropertyNameCaseInsensitive = true;

        if (!options.Converters.Any(converter => converter is JsonStringEnumConverter))
        {
            options.Converters.Add(new JsonStringEnumConverter());
        }
    }
}
