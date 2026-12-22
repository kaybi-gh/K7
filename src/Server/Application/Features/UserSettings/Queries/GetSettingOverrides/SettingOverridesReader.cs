using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Settings;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.UserSettings.Queries.GetSettingOverrides;

/// <summary>Lists what an account chose: the interface, then every inherited section, for all libraries then for each one.</summary>
internal static class SettingOverridesReader
{
    /// <param name="named">True for the account itself: the names it gave are shown.</param>
    public static async Task<IReadOnlyList<SettingOverrideDto>> ReadAsync(
        IInheritedSettingsService inheritedSettings,
        IUserSettingsService userSettings,
        IServerSettingsService serverSettings,
        IApplicationDbContext context,
        SettingsScope scope,
        bool named,
        CancellationToken cancellationToken)
    {
        var libraries = await context.Libraries
            .AsNoTracking()
            .OrderBy(library => library.Title)
            .Select(library => new { library.Id, library.Title })
            .ToListAsync(cancellationToken);

        var overrides = new List<SettingOverrideDto>(
            await InterfaceChoicesReader.ReadAsync(userSettings, serverSettings, context, scope, named, cancellationToken));
        foreach (var section in InheritedSettingsSections.All)
        {
            await AddAsync(section, scope with { LibraryId = null }, null);
            if (!section.PerLibrary)
                continue;

            foreach (var library in libraries)
                await AddAsync(section, scope with { LibraryId = library.Id }, library.Title);
        }

        return overrides;

        async Task AddAsync(InheritedSettingsSection section, SettingsScope target, string? libraryTitle)
        {
            var chosen = await inheritedSettings.GetOverridesAsync(section, target, cancellationToken);
            overrides.AddRange(chosen.Select(setting => new SettingOverrideDto
            {
                Section = section.Name,
                Name = setting.Name,
                LibraryId = target.LibraryId,
                LibraryTitle = libraryTitle,
                Value = setting.Value,
                Inherited = setting.Inherited
            }));
        }
    }
}
