using System.Text.Json;
using System.Text.Json.Nodes;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Settings;
using K7.Server.Domain.Settings;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Common.Settings;

public interface IInheritedSettingsMigrator
{
    Task MigrateAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Accounts used to store a complete copy of a section on their first change, which cut them off
/// from the later defaults of the server. Runs once: a copied value equal to the default of the
/// server follows it again, the others stay as choices of the account. What an account sees is
/// the same before and after.
/// </summary>
public class InheritedSettingsMigrator(
    IApplicationDbContext context,
    IServerSettingsService serverSettingsService,
    ILogger<InheritedSettingsMigrator> logger)
    : IInheritedSettingsMigrator
{
    public async Task MigrateAsync(CancellationToken cancellationToken = default)
    {
        if (await serverSettingsService.GetAsync(ServerSettingKeys.UserSettingsStoreChoicesOnly, cancellationToken))
            return;

        foreach (var section in InheritedSettingsSections.All)
            await MigrateSectionAsync(section, cancellationToken);

        // Saves the rows above in the same transaction: an interrupted start does it all again.
        await serverSettingsService.SetAsync(ServerSettingKeys.UserSettingsStoreChoicesOnly, true, cancellationToken);
    }

    private async Task MigrateSectionAsync(InheritedSettingsSection section, CancellationToken cancellationToken)
    {
        var libraryPrefix = $"{section.UserKey.Name}:Library:";

        var serverRows = await context.ServerSettings
            .AsNoTracking()
            .Where(s => s.Key == section.ServerKey.Name || s.Key.StartsWith(libraryPrefix))
            .ToListAsync(cancellationToken);
        var serverLayers = serverRows.ToDictionary(row => row.Key, row => Read(section, row) ?? []);
        var serverLayer = serverLayers.GetValueOrDefault(section.ServerKey.Name) ?? [];
        var server = SettingsOverlay.Merge(section, serverLayer);
        var serverLibraries = serverLayers
            .Where(pair => pair.Key != section.ServerKey.Name)
            .ToDictionary(pair => pair.Key, pair => pair.Value);

        if (section.FollowsSharedProfile)
        {
            var profileRows = await context.SharedProfileSettings
                .Where(s => s.Key == section.UserKey.Name)
                .ToListAsync(cancellationToken);
            foreach (var row in profileRows)
                Keep(section, row, server, [], context.SharedProfileSettings);
        }

        var userRows = await context.UserSettings
            .Where(s => s.Key == section.UserKey.Name || (section.PerLibrary && s.Key.StartsWith(libraryPrefix)))
            .ToListAsync(cancellationToken);

        foreach (var rows in userRows.GroupBy(row => row.UserId))
        {
            var general = rows.FirstOrDefault(row => row.Key == section.UserKey.Name);

            // The copy hid the defaults of each library too: a value one of them would now
            // replace has to stay.
            var below = serverLibraries.Values
                .Select(library => SettingsOverlay.Merge(section, serverLayer, library))
                .ToList();
            var generalLayer = general is null
                ? []
                : Keep(section, general, server, below, context.UserSettings);

            foreach (var row in rows.Where(row => row != general))
            {
                var library = serverLibraries.GetValueOrDefault(row.Key) ?? [];
                Keep(
                    section,
                    row,
                    SettingsOverlay.Merge(section, serverLayer, library, generalLayer),
                    [],
                    context.UserSettings);
            }
        }
    }

    /// <summary>Cuts a complete copy down to the settings that differ from what the account would inherit.</summary>
    private JsonObject Keep<TRow>(
        InheritedSettingsSection section,
        TRow row,
        JsonObject inherited,
        IReadOnlyList<JsonObject> alsoInherited,
        DbSet<TRow> rows)
        where TRow : BaseSetting
    {
        if (Read(section, row) is not { } copy)
            return [];

        var seen = SettingsOverlay.Merge(section, copy);
        var chosen = new[] { inherited }.Concat(alsoInherited)
            .SelectMany(settings => SettingsOverlay.Changed(section, settings, seen));
        var layer = SettingsOverlay.Record(section, [], seen, chosen);

        if (layer.Count == 0)
            rows.Remove(row);
        else
            row.Value = JsonSerializer.Serialize(layer.ToJsonString());

        return layer;
    }

    /// <summary>The settings of a row, or null when they cannot be read: the row is then left alone.</summary>
    private JsonObject? Read(InheritedSettingsSection section, BaseSetting row)
    {
        try
        {
            var stored = SettingsOverlay.Parse(JsonSerializer.Deserialize<string>(row.Value));
            SettingsOverlay.Merge(section, stored);
            return stored;
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Setting {Key} could not be read and is left as it is", row.Key);
            return null;
        }
    }
}
