using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Serialization;
using K7.Shared;
using K7.Shared.Constants;
using K7.Shared.Dtos;

namespace K7.Clients.Shared.Models;

/// <summary>
/// The sound settings this device chose for itself, because they depend on its headphones or
/// speakers: they never reach the account. What is null follows the account, then the server.
/// </summary>
public sealed record DeviceSoundSettings
{
    public bool? EqEnabled { get; init; }

    public string? EqPresetName { get; init; }

    /// <summary>Goes with <see cref="EqPresetName"/>: they are chosen and released together.</summary>
    public double[]? EqBands { get; init; }

    public double? LoudnessPreampDb { get; init; }

    public bool? LimiterEnabled { get; init; }

    public static DeviceSoundSettings Read(IDeviceStorageService storage)
    {
        if (storage.Get(PreferenceKeys.DEVICE_SOUND) is not { Length: > 0 } json)
            return new DeviceSoundSettings();

        try
        {
            return JsonSerializer.Deserialize(json, ClientJsonContext.Default.DeviceSoundSettings) ?? new DeviceSoundSettings();
        }
        catch (JsonException)
        {
            return new DeviceSoundSettings();
        }
    }

    public void Write(IDeviceStorageService storage)
    {
        if (Choices.Count == 0)
            storage.Remove(PreferenceKeys.DEVICE_SOUND);
        else
            storage.Set(PreferenceKeys.DEVICE_SOUND, JsonSerializer.Serialize(this, ClientJsonContext.Default.DeviceSoundSettings));
    }

    /// <summary>What the device plays with: its own choices, and <paramref name="settings"/> for the rest.</summary>
    public AudioPlayerSettingsDto Over(AudioPlayerSettingsDto settings) => settings with
    {
        EqEnabled = EqEnabled ?? settings.EqEnabled,
        EqPresetName = EqPresetName ?? settings.EqPresetName,
        EqBands = [.. EqBands ?? settings.EqBands],
        LoudnessPreampDb = LoudnessPreampDb ?? settings.LoudnessPreampDb,
        LimiterEnabled = LimiterEnabled ?? settings.LimiterEnabled
    };

    /// <summary>Takes what changed from <paramref name="before"/> to <paramref name="after"/> as chosen here.</summary>
    public DeviceSoundSettings WithChanges(AudioPlayerSettingsDto before, AudioPlayerSettingsDto after)
    {
        var equalizerChanged = before.EqPresetName != after.EqPresetName || !before.EqBands.SequenceEqual(after.EqBands);
        return new DeviceSoundSettings
        {
            EqEnabled = before.EqEnabled != after.EqEnabled ? after.EqEnabled : EqEnabled,
            EqPresetName = equalizerChanged ? after.EqPresetName : EqPresetName,
            EqBands = equalizerChanged ? [.. after.EqBands] : EqBands,
            LoudnessPreampDb = before.LoudnessPreampDb != after.LoudnessPreampDb ? after.LoudnessPreampDb : LoudnessPreampDb,
            LimiterEnabled = before.LimiterEnabled != after.LimiterEnabled ? after.LimiterEnabled : LimiterEnabled
        };
    }

    /// <summary>Same choices without the one of a setting, named as in <see cref="Choices"/>.</summary>
    public DeviceSoundSettings Without(string name) => new()
    {
        EqEnabled = name == NameOf(nameof(EqEnabled)) ? null : EqEnabled,
        EqPresetName = name == NameOf(nameof(EqPresetName)) ? null : EqPresetName,
        EqBands = name == NameOf(nameof(EqPresetName)) ? null : EqBands,
        LoudnessPreampDb = name == NameOf(nameof(LoudnessPreampDb)) ? null : LoudnessPreampDb,
        LimiterEnabled = name == NameOf(nameof(LimiterEnabled)) ? null : LimiterEnabled
    };

    /// <summary>
    /// What was chosen here, by JSON name in the music player section. The bands are not listed:
    /// they go with the preset.
    /// </summary>
    [JsonIgnore]
    public IReadOnlyDictionary<string, JsonNode> Choices
    {
        get
        {
            var choices = new Dictionary<string, JsonNode>();
            if (EqEnabled is { } eqEnabled)
                choices[NameOf(nameof(EqEnabled))] = JsonValue.Create(eqEnabled);
            if (EqPresetName is { } preset)
                choices[NameOf(nameof(EqPresetName))] = JsonValue.Create(preset);
            if (LoudnessPreampDb is { } preamp)
                choices[NameOf(nameof(LoudnessPreampDb))] = JsonValue.Create(preamp);
            if (LimiterEnabled is { } limiter)
                choices[NameOf(nameof(LimiterEnabled))] = JsonValue.Create(limiter);

            return choices;
        }
    }

    /// <summary><paramref name="settings"/> with the sound of the account, for what is sent to the server.</summary>
    public static AudioPlayerSettingsDto WithSoundOf(AudioPlayerSettingsDto account, AudioPlayerSettingsDto settings) => settings with
    {
        EqEnabled = account.EqEnabled,
        EqPresetName = account.EqPresetName,
        EqBands = account.EqBands,
        LoudnessPreampDb = account.LoudnessPreampDb,
        LimiterEnabled = account.LimiterEnabled
    };

    /// <summary>
    /// The choices of this device as the settings pages show them, each next to the value of the
    /// server. A choice the account made before takes no part: the one of the device wins.
    /// </summary>
    public IReadOnlyList<SettingOverrideDto> ToOverrides(AudioPlayerSettingsDto account, IReadOnlyList<SettingOverrideDto> accountChoices)
    {
        var inherited = new DeviceSoundSettings
        {
            EqEnabled = account.EqEnabled,
            EqPresetName = account.EqPresetName,
            LoudnessPreampDb = account.LoudnessPreampDb,
            LimiterEnabled = account.LimiterEnabled
        }.Choices;

        return [.. Choices.Select(choice => new SettingOverrideDto
        {
            Section = InheritedSettingsSectionNames.AudioPlayer,
            Name = choice.Key,
            Value = choice.Value,
            Inherited = accountChoices.FirstOrDefault(other =>
                    other.Section == InheritedSettingsSectionNames.AudioPlayer && other.Name == choice.Key) is { } accountChoice
                ? accountChoice.Inherited
                : inherited.GetValueOrDefault(choice.Key)
        })];
    }

    private static string NameOf(string property) => JsonNamingPolicy.CamelCase.ConvertName(property);
}
