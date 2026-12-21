using System.Text.Json;
using System.Text.Json.Nodes;
using FluentValidation.Results;
using K7.Server.Application.Common.Interfaces;
using K7.Shared.Dtos;
using ValidationException = K7.Server.Application.Common.Exceptions.ValidationException;

namespace K7.Server.Application.Common.Settings;

/// <summary>Whose settings are read or written. A null user reads the defaults of the server.</summary>
public readonly record struct SettingsScope(Guid? UserId, Guid? SharedProfileId = null, Guid? LibraryId = null);

/// <summary>
/// Settings an account inherits from the server. Only what the account chose is stored, so a
/// default changed by an administrator reaches every setting the account left alone.
/// </summary>
public interface IInheritedSettingsService
{
    Task<T> GetEffectiveAsync<T>(
        InheritedSettingsSection<T> section,
        SettingsScope scope,
        CancellationToken cancellationToken = default)
        where T : class, new();

    /// <summary>
    /// Saves a complete set, as clients without <see cref="PatchAsync"/> send it: the settings
    /// that differ from what the account sees now are the ones it just chose.
    /// </summary>
    Task ReplaceAsync<T>(
        InheritedSettingsSection<T> section,
        SettingsScope scope,
        T settings,
        CancellationToken cancellationToken = default)
        where T : class, new();

    Task PatchAsync(
        InheritedSettingsSection section,
        SettingsScope scope,
        SettingsPatchDto patch,
        CancellationToken cancellationToken = default);

    /// <summary>Every setting of the section follows the server again.</summary>
    Task ResetAsync(
        InheritedSettingsSection section,
        SettingsScope scope,
        CancellationToken cancellationToken = default);
}

public class InheritedSettingsService(
    IUserSettingsService userSettingsService,
    ISharedProfileSettingsService sharedProfileSettingsService,
    IServerSettingsService serverSettingsService)
    : IInheritedSettingsService
{
    public async Task<T> GetEffectiveAsync<T>(
        InheritedSettingsSection<T> section,
        SettingsScope scope,
        CancellationToken cancellationToken = default)
        where T : class, new() =>
        section.Read(await MergeAsync(section, scope, cancellationToken));

    public async Task ReplaceAsync<T>(
        InheritedSettingsSection<T> section,
        SettingsScope scope,
        T settings,
        CancellationToken cancellationToken = default)
        where T : class, new()
    {
        var current = await MergeAsync(section, scope, cancellationToken);
        var next = SettingsOverlay.Merge(section, section.Write(settings));
        var layer = await ReadOwnLayerAsync(section, scope, cancellationToken);
        var chosen = SettingsOverlay.Changed(section, current, next);

        await WriteOwnLayerAsync(
            section, scope, SettingsOverlay.Record(section, layer, next, chosen), cancellationToken);
    }

    public async Task PatchAsync(
        InheritedSettingsSection section,
        SettingsScope scope,
        SettingsPatchDto patch,
        CancellationToken cancellationToken = default)
    {
        var released = section.WithLinked(patch.FollowServer.Select(name => Resolve(section, name).Name));
        var own = await ReadOwnLayerAsync(section, scope, cancellationToken);
        var layer = SettingsOverlay.Pick(
            section,
            own,
            SettingsOverlay.Decided(section, own).Where(name => !released.Contains(name)).ToHashSet());

        if (patch.Values.Count > 0)
        {
            var below = await ReadInheritedLayersAsync(section, scope, cancellationToken);
            var api = section.ToApiJson(SettingsOverlay.Merge(section, [.. below, layer]));
            var chosen = new List<string>();
            foreach (var (name, value) in patch.Values)
            {
                var setting = Resolve(section, name);
                if (value is null && !setting.AllowsNull)
                    throw Invalid(name, "A value is required.");

                // A null here is "not chosen", which FollowServer says.
                if (value is null && setting.NullIsUnset)
                    throw Invalid(name, "Use followServer to stop overriding this setting.");

                api[setting.ApiName] = value?.DeepClone();
                chosen.Add(setting.Name);
            }

            JsonObject next;
            try
            {
                next = section.FromApiJson(api);
            }
            catch (JsonException)
            {
                throw Invalid(section.Name, "A value has the wrong type.");
            }

            var validation = section.Validate(next);
            if (!validation.IsValid)
                throw new ValidationException(validation.Errors);

            layer = SettingsOverlay.Record(section, layer, next, chosen);
        }

        await WriteOwnLayerAsync(section, scope, layer, cancellationToken);
    }

    public Task ResetAsync(
        InheritedSettingsSection section,
        SettingsScope scope,
        CancellationToken cancellationToken = default) =>
        WriteOwnLayerAsync(section, scope, [], cancellationToken);

    private static InheritedSetting Resolve(InheritedSettingsSection section, string name) =>
        section.Properties.FirstOrDefault(p => string.Equals(p.ApiName, name, StringComparison.OrdinalIgnoreCase))
        ?? throw Invalid(name, "Unknown setting.");

    private static ValidationException Invalid(string name, string message) =>
        new([new ValidationFailure(name, message)]);

    private async Task<JsonObject> MergeAsync(
        InheritedSettingsSection section,
        SettingsScope scope,
        CancellationToken cancellationToken)
    {
        var layers = await ReadInheritedLayersAsync(section, scope, cancellationToken);
        layers.Add(await ReadOwnLayerAsync(section, scope, cancellationToken));
        return SettingsOverlay.Merge(section, layers);
    }

    /// <summary>
    /// What the scope starts from, weakest first. The choices an account made for every library
    /// win over the defaults the server has for one library.
    /// </summary>
    private async Task<List<JsonObject>> ReadInheritedLayersAsync(
        InheritedSettingsSection section,
        SettingsScope scope,
        CancellationToken cancellationToken)
    {
        var layers = new List<JsonObject>
        {
            SettingsOverlay.Parse(await serverSettingsService.GetAsync(section.ServerKey, cancellationToken))
        };

        if (section.PerLibrary && scope.LibraryId is { } libraryId)
        {
            layers.Add(SettingsOverlay.Parse(
                await serverSettingsService.GetAsync(section.ServerKeyFor(libraryId), cancellationToken)));
            layers.Add(await ReadOwnLayerAsync(section, scope with { LibraryId = null }, cancellationToken));
        }

        return layers;
    }

    private async Task<JsonObject> ReadOwnLayerAsync(
        InheritedSettingsSection section,
        SettingsScope scope,
        CancellationToken cancellationToken)
    {
        var key = section.UserKeyFor(scope.LibraryId);
        if (section.FollowsSharedProfile && scope.SharedProfileId is { } profileId)
            return SettingsOverlay.Parse(await sharedProfileSettingsService.GetAsync(profileId, key, cancellationToken));

        return scope.UserId is { } userId
            ? SettingsOverlay.Parse(await userSettingsService.GetAsync(userId, key, cancellationToken))
            : [];
    }

    private async Task WriteOwnLayerAsync(
        InheritedSettingsSection section,
        SettingsScope scope,
        JsonObject layer,
        CancellationToken cancellationToken)
    {
        var key = section.UserKeyFor(scope.LibraryId);
        if (section.FollowsSharedProfile && scope.SharedProfileId is { } profileId)
        {
            await (layer.Count == 0
                ? sharedProfileSettingsService.RemoveAsync(profileId, key, cancellationToken)
                : sharedProfileSettingsService.SetAsync(profileId, key, layer.ToJsonString(), cancellationToken));
            return;
        }

        var userId = Guard.Against.Null(scope.UserId);
        await (layer.Count == 0
            ? userSettingsService.RemoveAsync(userId, key, cancellationToken)
            : userSettingsService.SetAsync(userId, key, layer.ToJsonString(), cancellationToken));
    }
}
