using K7.Server.Domain.Enums;
using K7.Shared.Enums;
using K7.Shared.Theming;

namespace K7.Shared.Json;

// Request bodies the clients used to send as anonymous objects. A source-generated JSON
// context cannot describe an anonymous type, so each body has a name here. The JSON is the
// same: camelCase property names, null properties left out.

public sealed record PlaybackProgressBody(
    Guid MediaId,
    Guid SessionId,
    Guid ReferenceId,
    double Position,
    double Duration,
    int State,
    Guid? DeviceId,
    Guid? PlaylistId,
    Guid? SharedProfileId,
    Guid? SyncPlayGroupId,
    int? AudioTrackIndex,
    int? SubtitleTrackIndex,
    Guid? IndexedFileId);

public sealed record RatingValueBody(int Value);

public sealed record WatchStateBody(bool Watched, WatchStateScope Scope);

public sealed record PinBody(string? Pin);

public sealed record ContentRestrictionProfileBody(Guid? ContentRestrictionProfileId);

public sealed record MediaIdBody(Guid MediaId);

public sealed record LanguageBody(string Language);

public sealed record ThemeBody(string Theme);

public sealed record ThemesBody(IReadOnlyList<CustomThemeDto> Themes);

public sealed record CardsBody(MediaCardPreferencesDto Cards);

public sealed record SkinsBody(AppearanceSettingsDto Skins, Dictionary<DeviceType, AppearanceSettingsDto> DeviceSkins);

public sealed record IsActiveBody(bool IsActive);

public sealed record RestrictionProfileBody(Guid? ProfileId);

public sealed record RemoteUrlBody(string RemoteUrl);

public sealed record AcceptPeerBody(IReadOnlyList<Guid> SharedLibraryIds, bool AutoShareNewLibraries);

public sealed record CreateApiKeyBody(string Name, ApiKeyScope Scope, DateTime? ExpiresAt);

public sealed record NameBody(string Name);

public sealed record LastFmCompleteBody(string Token, IReadOnlyList<string>? MediaTypes);

public sealed record TraktPollBody(string DeviceCode, IReadOnlyList<string>? MediaTypes, string? DisplayName);

public sealed record SmartPlaylistBody(string Prompt, int Count);

public sealed record CollectionTitleBody(MediaType MediaType, string ExternalId);

public sealed record HiddenBody(bool Hidden);

public sealed record ClientErrorReportBody(string Message, string? Source, string? StackTrace, string? DeviceId);

public sealed record AuthTraceBody(string Stage, string Detail, string? DeviceId);
