using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Settings;
using K7.Server.Application.Features.CardPages;
using K7.Server.Application.Features.CustomNav;
using K7.Server.Application.Features.Home.Services;
using K7.Server.Domain.Settings;
using K7.Shared.Constants;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Home;
using K7.Shared.Enums;
using K7.Shared.Theming;

namespace K7.Server.Application.Features.UserSettings.Queries.GetSettingOverrides;

/// <summary>Lists the interface settings an account chose, in the order of its pages.</summary>
internal static class InterfaceChoicesReader
{
    public static async Task<IReadOnlyList<SettingOverrideDto>> ReadAsync(
        IUserSettingsService userSettings,
        IServerSettingsService serverSettings,
        IApplicationDbContext context,
        SettingsScope scope,
        bool named,
        CancellationToken cancellationToken)
    {
        if (scope.UserId is not { } userId)
            return [];

        var choices = new List<SettingOverrideDto>();
        var language = await userSettings.GetAsync(userId, UserSettingKeys.Language, cancellationToken);
        if (!string.IsNullOrEmpty(language))
        {
            var server = await serverSettings.GetAsync(ServerSettingKeys.DefaultLanguage, cancellationToken) ?? "en";
            choices.Add(AppearanceChoices.Choice(InterfaceSettingNames.Language, language, server));
        }

        if (Parse(await userSettings.GetAsync(userId, UserSettingKeys.Appearance, cancellationToken)) is { } appearance)
        {
            choices.AddRange(AppearanceChoices.List(
                appearance,
                await serverSettings.GetAsync(ServerSettingKeys.DefaultTheme, cancellationToken) ?? BuiltInThemes.DefaultDarkId,
                AppearanceSkins.ParseSet(await serverSettings.GetAsync(ServerSettingKeys.DefaultSkins, cancellationToken)),
                ServerThemes.Parse(await serverSettings.GetAsync(ServerSettingKeys.ServerThemes, cancellationToken)),
                MediaCardStyles.Parse(await serverSettings.GetAsync(ServerSettingKeys.DefaultCardStyle, cancellationToken))));
        }

        if (await userSettings.GetAsync(userId, UserSettingKeys.CustomNavLayout, cancellationToken) is { } navigation)
        {
            choices.Add(AppearanceChoices.Whole(InterfaceSettingNames.Navigation, await CustomNavDifferences.ReadAsync(
                context,
                CustomNavLayoutParser.ParseOrDefault(navigation),
                CustomNavLayoutParser.ParseOrDefault(await serverSettings.GetAsync(ServerSettingKeys.CustomNavLayout, cancellationToken)),
                named,
                cancellationToken)));
        }

        // A shared profile has a home of its own, set up on its page.
        if (scope.SharedProfileId is null
            && await userSettings.GetAsync(userId, UserSettingKeys.HomeLayout, cancellationToken) is { } home)
        {
            choices.Add(AppearanceChoices.Whole(InterfaceSettingNames.Home, await CompareHomeAsync(home)));
        }

        await AddCardPageAsync(CardPage.Explore, InterfaceSettingNames.Explore);
        await AddCardPageAsync(CardPage.MySpace, InterfaceSettingNames.MySpace);
        return choices;

        async Task AddCardPageAsync(CardPage page, string name)
        {
            var own = CardPageLayouts.Parse(await userSettings.GetAsync(userId, CardPageLayouts.UserKey(page), cancellationToken));
            var clicks = page == CardPage.Explore
                ? ParseGeneral(await userSettings.GetAsync(userId, UserSettingKeys.GeneralPreferences, cancellationToken))
                : new GeneralPreferencesDto();
            if (own is null && clicks.ExploreTapActions.Count == 0)
                return;

            var server = CardPageLayouts.Parse(await serverSettings.GetAsync(CardPageLayouts.ServerKey(page), cancellationToken)) ?? new();
            choices.Add(AppearanceChoices.Whole(name, await CardPageDifferences.ReadAsync(
                context, page, own ?? server, server, clicks, userId, named, cancellationToken)));
        }

        async Task<IReadOnlyList<SettingOverrideDetailDto>> CompareHomeAsync(string json)
        {
            if (ParseHome(json) is not { } own)
                return [];

            if (ParseHome(await serverSettings.GetAsync(ServerSettingKeys.HomeLayout, cancellationToken)) is { } server)
                return HomeLayoutDifferences.List(own, server, named);

            // Rows that follow what the account watched come and go on the default home: not a choice.
            var rows = own.Rows.Where(row => row.Id != DefaultHomeLayout.BecauseYouWatchedId && row.Id != DefaultHomeLayout.BecauseYouLikeId);
            return HomeLayoutDifferences.List(
                own with { Rows = [.. rows] },
                await DefaultHomeLayout.BuildAsync(context, null, userId, cancellationToken),
                named);
        }
    }

    private static GeneralPreferencesDto ParseGeneral(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new GeneralPreferencesDto();

        try
        {
            return JsonSerializer.Deserialize<GeneralPreferencesDto>(json) ?? new GeneralPreferencesDto();
        }
        catch (JsonException)
        {
            return new GeneralPreferencesDto();
        }
    }

    private static HomeLayoutDto? ParseHome(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            return JsonSerializer.Deserialize<HomeLayoutDto>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static AppearancePreferencesDto? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            return JsonSerializer.Deserialize<AppearancePreferencesDto>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
