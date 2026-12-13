using System.Text.Json;
using System.Text.Json.Serialization;
using K7.Shared.Theming;

namespace K7.Shared.Json;

// Source-generated metadata for the JSON K7 stores as text (server settings, preferences).
// Each context keeps the options the matching code used before, so stored values read and
// write the same: change one only together with the data it describes.

/// <summary>Default options: PascalCase names, enums as numbers.</summary>
[JsonSerializable(typeof(AppearanceSettingsDto))]
[JsonSerializable(typeof(ServerSkinsDto))]
[JsonSerializable(typeof(Dictionary<Guid, string>))]
public sealed partial class K7PlainJsonContext : JsonSerializerContext
{
}

/// <summary>Web options: camelCase names, case-insensitive reads.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(MediaCardPreferencesDto))]
[JsonSerializable(typeof(List<CustomThemeDto>))]
[JsonSerializable(typeof(IReadOnlyCollection<CustomThemeDto>))]
public sealed partial class K7WebJsonContext : JsonSerializerContext
{
}
