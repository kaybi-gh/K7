using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentValidation.Results;
using K7.Server.Application.Features.VideoPlayerSettings.Commands.UpdateUserVideoPlayerSettings;
using K7.Server.Domain.Settings;
using K7.Shared.Constants;
using K7.Shared.Dtos;
using K7.Shared.Json;

namespace K7.Server.Application.Common.Settings;

/// <summary>
/// A group of settings with a default on the server that accounts override one setting at a time.
/// </summary>
public abstract class InheritedSettingsSection
{
    protected InheritedSettingsSection(
        string name,
        Type settingsType,
        SettingKey<string> userKey,
        SettingKey<string> serverKey)
    {
        Name = name;
        UserKey = userKey;
        ServerKey = serverKey;

        var nullability = new NullabilityInfoContext();
        Properties = settingsType
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p is { CanRead: true, CanWrite: true })
            .Select(p => new InheritedSetting(
                p.Name,
                JsonNamingPolicy.CamelCase.ConvertName(p.Name),
                Nullable.GetUnderlyingType(p.PropertyType) is not null,
                nullability.Create(p).WriteState == NullabilityState.Nullable))
            .ToList();
    }

    /// <summary>Name in the API, one of <see cref="InheritedSettingsSectionNames"/>.</summary>
    public string Name { get; }

    public SettingKey<string> UserKey { get; }

    public SettingKey<string> ServerKey { get; }

    /// <summary>The section can be set for one library, on the server and by the account.</summary>
    public bool PerLibrary { get; init; }

    /// <summary>An active shared profile replaces the account: it holds the overrides.</summary>
    public bool FollowsSharedProfile { get; init; }

    /// <summary>Settings that only make sense together: choosing one chooses the others.</summary>
    public IReadOnlyList<IReadOnlyList<string>> LinkedProperties { get; init; } = [];

    public IReadOnlyList<InheritedSetting> Properties { get; }

    public SettingKey<string> UserKeyFor(Guid? libraryId) => KeyFor(UserKey, libraryId);

    public SettingKey<string> ServerKeyFor(Guid? libraryId) => KeyFor(ServerKey, libraryId);

    /// <summary>Every setting at the value K7 ships with, in the stored form.</summary>
    public abstract JsonObject BuiltIn();

    /// <summary>Same settings, written the way this version stores them. Unreadable JSON throws.</summary>
    public abstract JsonObject Canonicalize(JsonObject stored);

    public abstract JsonObject ToApiJson(JsonObject stored);

    /// <summary>Reads settings sent by a client. Throws <see cref="JsonException"/> on a value of the wrong type.</summary>
    public abstract JsonObject FromApiJson(JsonObject api);

    public abstract ValidationResult Validate(JsonObject stored);

    /// <summary>The settings named here and the ones linked to them.</summary>
    public IReadOnlySet<string> WithLinked(IEnumerable<string> names)
    {
        var result = names.ToHashSet(StringComparer.Ordinal);
        foreach (var group in LinkedProperties.Where(g => g.Any(result.Contains)).ToList())
            result.UnionWith(group);

        return result;
    }

    private SettingKey<string> KeyFor(SettingKey<string> key, Guid? libraryId) =>
        PerLibrary && libraryId is { } id ? new SettingKey<string>($"{key.Name}:Library:{id}") : key;
}

/// <param name="Name">Name in the stored JSON.</param>
/// <param name="ApiName">Name in the API.</param>
/// <param name="NullIsUnset">A null means "not chosen": the JSON predates the setting.</param>
/// <param name="AllowsNull">A client may send null.</param>
public sealed record InheritedSetting(string Name, string ApiName, bool NullIsUnset, bool AllowsNull);

public sealed class InheritedSettingsSection<T> : InheritedSettingsSection
    where T : class, new()
{
    private static readonly JsonSerializerOptions _apiOptions = K7JsonSerializerOptions.CreateDefault();

    private readonly Func<T> _createBuiltIn;
    private readonly Func<T, ValidationResult>? _validate;

    public InheritedSettingsSection(
        string name,
        SettingKey<string> userKey,
        SettingKey<string> serverKey,
        Func<T>? createBuiltIn = null,
        Func<T, ValidationResult>? validate = null)
        : base(name, typeof(T), userKey, serverKey)
    {
        _createBuiltIn = createBuiltIn ?? (() => new T());
        _validate = validate;
    }

    public JsonObject Write(T settings) => JsonSerializer.SerializeToNode(settings)!.AsObject();

    public T Read(JsonObject stored) => stored.Deserialize<T>() ?? _createBuiltIn();

    public override JsonObject BuiltIn() => Write(_createBuiltIn());

    public override JsonObject Canonicalize(JsonObject stored) => Write(Read(stored));

    public override JsonObject ToApiJson(JsonObject stored) =>
        JsonSerializer.SerializeToNode(Read(stored), _apiOptions)!.AsObject();

    public override JsonObject FromApiJson(JsonObject api) =>
        Write(api.Deserialize<T>(_apiOptions) ?? _createBuiltIn());

    public override ValidationResult Validate(JsonObject stored) =>
        _validate?.Invoke(Read(stored)) ?? new ValidationResult();
}

public static class InheritedSettingsSections
{
    public static readonly InheritedSettingsSection<VideoPlayerSettingsDto> VideoPlayer = new(
        InheritedSettingsSectionNames.VideoPlayer,
        UserSettingKeys.VideoPlayerSettings,
        ServerSettingKeys.VideoPlayerSettings,
        () => new VideoPlayerSettingsDto { RememberTrackSelection = true },
        settings => new UpdateUserVideoPlayerSettingsCommandValidator()
            .Validate(new UpdateUserVideoPlayerSettingsCommand { Settings = settings }));

    public static readonly InheritedSettingsSection<AudioPlayerSettingsDto> AudioPlayer = new(
        InheritedSettingsSectionNames.AudioPlayer,
        UserSettingKeys.AudioPlayerSettings,
        ServerSettingKeys.AudioPlayerSettings,
        () => new AudioPlayerSettingsDto { RememberMusicSession = true })
    {
        LinkedProperties = [[nameof(AudioPlayerSettingsDto.EqPresetName), nameof(AudioPlayerSettingsDto.EqBands)]]
    };

    public static readonly InheritedSettingsSection<VideoPlaybackPolicySettingsDto> VideoPlaybackPolicy = new(
        InheritedSettingsSectionNames.VideoPlaybackPolicy,
        UserSettingKeys.VideoPlaybackPolicy,
        ServerSettingKeys.VideoPlaybackPolicy)
    {
        FollowsSharedProfile = true
    };

    public static readonly InheritedSettingsSection<AudioPlaybackPolicySettingsDto> AudioPlaybackPolicy = new(
        InheritedSettingsSectionNames.AudioPlaybackPolicy,
        UserSettingKeys.AudioPlaybackPolicy,
        ServerSettingKeys.AudioPlaybackPolicy)
    {
        FollowsSharedProfile = true
    };

    public static readonly InheritedSettingsSection<TrackSelectionPreferencesDto> TrackSelection = new(
        InheritedSettingsSectionNames.TrackSelection,
        UserSettingKeys.TrackSelectionPreferences,
        ServerSettingKeys.TrackSelectionPreferences)
    {
        PerLibrary = true
    };

    public static readonly IReadOnlyList<InheritedSettingsSection> All =
        [VideoPlayer, AudioPlayer, VideoPlaybackPolicy, AudioPlaybackPolicy, TrackSelection];

    public static InheritedSettingsSection? Find(string name) =>
        All.FirstOrDefault(section => string.Equals(section.Name, name, StringComparison.OrdinalIgnoreCase));
}
