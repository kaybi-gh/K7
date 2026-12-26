using System.Text.Json;
using System.Text.Json.Serialization;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Shared.Dtos;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Dtos.Entities.Metadatas.Files.Tracks;
using K7.Shared.Dtos.Home;
using K7.Shared.Dtos.Rules;
using K7.Shared.Dtos.Devices;
using K7.Shared.Dtos.SharedProfiles;
using K7.Shared.Dtos.Users;
using K7.Shared.Theming;

namespace K7.Clients.Shared.Serialization;

// Source-generated JSON metadata of what the clients keep on the device (preferences, caches,
// files), so they serialize without reflection under NativeAOT. Each context keeps the options
// the code used before, so values already stored on a device are read back the same way.

/// <summary>
/// Default options (PascalCase names, enums as numbers), reads case-insensitive: the
/// <c>JsonSerializer</c> calls that passed no options, or only case-insensitive reads.
/// </summary>
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(double[]))]
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(HashSet<Guid>))]
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSerializable(typeof(Dictionary<string, string[]>))]
[JsonSerializable(typeof(ServerInfoDto))]
[JsonSerializable(typeof(List<LocalUser>))]
[JsonSerializable(typeof(List<SharedProfileDto>))]
[JsonSerializable(typeof(MusicSessionSnapshotDto))]
[JsonSerializable(typeof(AppearancePreferencesDto))]
[JsonSerializable(typeof(DeviceCodecSummaryDto))]
[JsonSerializable(typeof(DeviceSoundSettings))]
[JsonSerializable(typeof(SubtitleFileTrackDto[]))]
[JsonSerializable(typeof(RuleGroupDto))]
[JsonSerializable(typeof(IntelligentSearchRequest))]
public sealed partial class ClientJsonContext : JsonSerializerContext
{
}

/// <summary>Same options as <see cref="ClientJsonContext"/>, for the private caches of this project.</summary>
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(AppearanceCache.Entry))]
[JsonSerializable(typeof(HomeFeedStore.SkeletonShape))]
[JsonSerializable(typeof(SettingsPageMemory.Snapshot), TypeInfoPropertyName = "SettingsPagesSnapshot")]
internal sealed partial class ClientInternalJsonContext : JsonSerializerContext
{
}

/// <summary>Web options (camelCase, case-insensitive reads).</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(List<StoredSession.StoredClaim>))]
internal sealed partial class ClientWebJsonContext : JsonSerializerContext
{
}

/// <summary>
/// Options of the server API (camelCase, nulls left out, enums as strings, cycles ignored),
/// for the caches that hold server payloads as they came.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true,
    ReferenceHandler = JsonKnownReferenceHandler.IgnoreCycles)]
[JsonSerializable(typeof(CustomNavStore.CustomNavCacheEntry))]
internal sealed partial class ClientApiJsonContext : JsonSerializerContext
{
}

/// <summary>
/// Options of the page filters (camelCase, case-insensitive reads, enums as strings), kept in
/// preferences and in the address of a page. The filter states of the pages are in the UI
/// project, which has its own context with the same options.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(RuleGroupDto))]
[JsonSerializable(typeof(IntelligentSearchRequest))]
public sealed partial class PageFilterJsonContext : JsonSerializerContext
{
}
