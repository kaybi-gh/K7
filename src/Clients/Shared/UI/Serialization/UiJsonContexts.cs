using System.Text.Json;
using System.Text.Json.Serialization;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Players;
using K7.Clients.Shared.UI.Pages;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Clients.Shared.UI.Pages.MySpace;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Scrobbling;
using K7.Shared.Theming;
using SharedDtos = K7.Shared.Dtos;

namespace K7.Clients.Shared.UI.Serialization;

// Source-generated JSON metadata of the UI (device caches, page filters, settings snapshots), so
// it serializes without reflection under NativeAOT. Each context keeps the options the code used
// before, so values already stored on a device are read back the same way.

/// <summary>Default options (PascalCase names, enums as numbers), reads case-insensitive.</summary>
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(MySpacePage.Snapshot))]
[JsonSerializable(typeof(VideoPlayer.LadderLevelDto))]
[JsonSerializable(typeof(List<VideoPlayer.LadderLevelDto>))]
internal sealed partial class UiJsonContext : JsonSerializerContext
{
}

/// <summary>Options of the server API, for the caches that hold what the server sent.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true,
    ReferenceHandler = JsonKnownReferenceHandler.IgnoreCycles)]
[JsonSerializable(typeof(CustomNavBar.CustomNavBarOverflowEntry))]
[JsonSerializable(typeof(ExplorePage.Snapshot))]
internal sealed partial class UiApiJsonContext : JsonSerializerContext
{
}

/// <summary>
/// Options of the page filters (camelCase, case-insensitive reads, enums as strings), the same
/// as <see cref="K7.Clients.Shared.Serialization.PageFilterJsonContext"/>.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(BackgroundTasksFilterState))]
[JsonSerializable(typeof(DiagnosticsFilterState))]
[JsonSerializable(typeof(AdminPlaybackHistoryFilterState))]
[JsonSerializable(typeof(AdminDevicesFilterState))]
[JsonSerializable(typeof(MyRequestsFilterState))]
[JsonSerializable(typeof(AdminRequestsFilterState))]
[JsonSerializable(typeof(ScrobblingFilterState))]
[JsonSerializable(typeof(AdminRestrictionsFilterState))]
[JsonSerializable(typeof(AdminNotificationsFilterState))]
[JsonSerializable(typeof(AdminReportsFilterState))]
[JsonSerializable(typeof(AdminLibraryGroupsFilterState))]
[JsonSerializable(typeof(AdminLibrariesFilterState))]
[JsonSerializable(typeof(AdminUsersFilterState))]
[JsonSerializable(typeof(AdminRetrospectivesFilterState))]
[JsonSerializable(typeof(MediaSharesFilterState))]
[JsonSerializable(typeof(UserPlaybackHistoryFilterState))]
[JsonSerializable(typeof(UserWatchStatsFilterState))]
[JsonSerializable(typeof(AdminWatchStatsFilterState))]
[JsonSerializable(typeof(LibraryGroupFilterState))]
[JsonSerializable(typeof(MySpaceCollectionsPage.MySpaceCollectionsFilterState))]
[JsonSerializable(typeof(MySpacePlaylistsPage.MySpacePlaylistsFilterState))]
[JsonSerializable(typeof(MySpaceReviewsPage.MySpaceReviewsFilterState))]
[JsonSerializable(typeof(SocialUserProfileView.SocialUserProfileFilterState))]
internal sealed partial class UiPageFilterJsonContext : JsonSerializerContext
{
}

/// <summary>
/// Options of <see cref="Helpers.SettingsFormTracker{T}"/> (camelCase, nulls left out). The tracker
/// looks its type up here: a form state missing from this list fails on its first use.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AppearancePreferencesDto))]
[JsonSerializable(typeof(MediaCardPreferencesDto))]
[JsonSerializable(typeof(UserMediaRequestPolicyDto))]
[JsonSerializable(typeof(SharedDtos.PasswordPolicyDto))]
[JsonSerializable(typeof(CardPageEditModel))]
[JsonSerializable(typeof(CustomNavLayoutEditModel))]
[JsonSerializable(typeof(DiscoveryPreferencesDto))]
[JsonSerializable(typeof(DiscoverySettingsDto))]
[JsonSerializable(typeof(ScrobblingSettingsDto))]
[JsonSerializable(typeof(AdminAudioPlaybackPanel.AudioFormState), TypeInfoPropertyName = "AdminAudioFormState")]
[JsonSerializable(typeof(AdminHomeLayoutPanel.HomeFormState), TypeInfoPropertyName = "AdminHomeFormState")]
[JsonSerializable(typeof(AdminVideoPlaybackPanel.VideoFormState), TypeInfoPropertyName = "AdminVideoFormState")]
[JsonSerializable(typeof(SettingsAudioPlayerPage.AudioFormState), TypeInfoPropertyName = "UserAudioFormState")]
[JsonSerializable(typeof(SettingsHomePage.HomeFormState), TypeInfoPropertyName = "UserHomeFormState")]
[JsonSerializable(typeof(SettingsLibrariesPage.LibrariesFormState))]
[JsonSerializable(typeof(SettingsSocialPage.SocialFormState))]
[JsonSerializable(typeof(SettingsVideoPlaybackPage.VideoFormState), TypeInfoPropertyName = "UserVideoFormState")]
[JsonSerializable(typeof(SharedDtos.TranscodeSettingsDto))]
[JsonSerializable(typeof(SharedDtos.MusicIntelligenceSettingsDto))]
[JsonSerializable(typeof(SharedDtos.Federation.Social.FederationSocialPolicyDto))]
internal sealed partial class SettingsFormJsonContext : JsonSerializerContext
{
}

/// <summary>The webhook settings of a notification rule.</summary>
internal sealed record WebhookProviderConfig(
    [property: JsonPropertyName("url")] string? Url,
    [property: JsonPropertyName("method")] string? Method,
    [property: JsonPropertyName("headers")] Dictionary<string, string>? Headers);

/// <summary>Default options, written indented: the webhook settings and the raw payload template.</summary>
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(Dictionary<string, string>))]
internal sealed partial class UiIndentedJsonContext : JsonSerializerContext
{
}

/// <summary>Default options, compact.</summary>
[JsonSourceGenerationOptions]
[JsonSerializable(typeof(WebhookProviderConfig))]
internal sealed partial class UiCompactJsonContext : JsonSerializerContext
{
}
