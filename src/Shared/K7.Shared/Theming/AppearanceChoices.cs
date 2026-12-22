using System.Text.Json.Nodes;
using K7.Shared.Constants;
using K7.Shared.Dtos;
using K7.Shared.Enums;

namespace K7.Shared.Theming;

/// <summary>
/// The parts of the appearance an account chose, next to the ones of the server, and the way
/// back to the server for one of them on every type of device.
/// </summary>
public static class AppearanceChoices
{
    public static IReadOnlyList<SettingOverrideDto> List(
        AppearancePreferencesDto preferences,
        string serverThemeId,
        ServerSkinsDto? serverSkins,
        IReadOnlyList<CustomThemeDto> serverThemes,
        MediaCardPreferencesDto? serverCards = null)
    {
        var sets = Sets(preferences).ToList();
        var choices = new List<SettingOverrideDto>();

        // A theme that was deleted since shows the one of the server.
        var themes = sets.Select(set => set.ThemeId).OfType<string>().Select(FindTheme).OfType<string>().Distinct().ToList();
        if (themes.Count > 0)
            choices.Add(Choice(InterfaceSettingNames.Theme, Values(themes), FindTheme(serverThemeId) ?? serverThemeId));

        var corners = sets.Where(set => set.OwnsCorners).Select(set => set.CornerStyle.ToString()).Distinct().ToList();
        if (corners.Count > 0)
        {
            var server = serverSkins?.Default.CornerStyle ?? AppearanceCornerStyle.Default;
            choices.Add(Choice(InterfaceSettingNames.Corners, Values(corners), server.ToString()));
        }

        AddWhole(InterfaceSettingNames.MediaPages, set => set.OwnsMediaPages, AppearanceDifferences.MediaPages);
        AddWhole(InterfaceSettingNames.MusicPlayer, set => set.OwnsAudioPlayer, AppearanceDifferences.MusicPlayer);
        AddWhole(InterfaceSettingNames.VideoPlayer, set => set.OwnsVideoPlayer, AppearanceDifferences.VideoPlayer);
        if (preferences.Cards is { } cards)
            choices.Add(Whole(InterfaceSettingNames.Cards, AppearanceDifferences.Cards(cards, serverCards ?? new())));

        return choices;

        void AddWhole(
            string name,
            Func<AppearanceSettingsDto, bool> owns,
            Func<AppearanceSettingsDto, AppearanceSettingsDto, string[], List<SettingOverrideDetailDto>> compare)
        {
            if (sets.Any(owns))
                choices.Add(Whole(name, AppearanceDifferences.List(preferences, serverSkins, owns, compare)));
        }

        // Built-in themes go by their id, translated by the client. The others have a name.
        string? FindTheme(string id) =>
            BuiltInThemes.Contains(id)
                ? id
                : serverThemes.Concat(preferences.CustomThemes).FirstOrDefault(theme => theme.Id == id)?.Name;
    }

    /// <summary>A page the account made its own, with each of its settings that differs from the server.</summary>
    public static SettingOverrideDto Whole(string name, IReadOnlyList<SettingOverrideDetailDto>? details = null) => new()
    {
        Section = InheritedSettingsSectionNames.Interface,
        Name = name,
        Details = details ?? []
    };

    public static SettingOverrideDto Choice(string name, JsonNode? value, JsonNode? inherited) => new()
    {
        Section = InheritedSettingsSectionNames.Interface,
        Name = name,
        Value = value,
        Inherited = inherited
    };

    /// <summary>Gives one part back to the server. False when <paramref name="name"/> is not part of the appearance.</summary>
    public static bool Release(AppearancePreferencesDto preferences, string name)
    {
        switch (name)
        {
            case InterfaceSettingNames.Theme:
                ForEachSet(set => set.ThemeId = null);
                return true;
            case InterfaceSettingNames.Corners:
                ForEachSet(set =>
                {
                    set.CornerStyle = AppearanceCornerStyle.Default;
                    set.CornerStyleOwn = false;
                });
                return true;
            case InterfaceSettingNames.MediaPages:
                ForEachSet(set => set.ResetMediaPages());
                return true;
            case InterfaceSettingNames.MusicPlayer:
                ForEachSet(set => set.ResetAudioPlayer());
                return true;
            case InterfaceSettingNames.VideoPlayer:
                ForEachSet(set => set.ResetVideoPlayer());
                return true;
            case InterfaceSettingNames.Cards:
                preferences.Cards = null;
                return true;
            default:
                return false;
        }

        void ForEachSet(Action<AppearanceSettingsDto> release)
        {
            foreach (var set in Sets(preferences))
                release(set);
        }
    }

    private static IEnumerable<AppearanceSettingsDto> Sets(AppearancePreferencesDto preferences) =>
        preferences.DeviceOverrides.Values.Prepend(preferences.Default);

    // Types of device may each have their own value.
    private static JsonNode? Values(List<string> values) =>
        values.Count == 1 ? JsonValue.Create(values[0]) : new JsonArray([.. values.Select(value => (JsonNode?)JsonValue.Create(value))]);
}
