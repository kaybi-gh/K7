using K7.Clients.Shared.Models;
using K7.Shared.Constants;
using K7.Shared.Dtos;
using K7.Shared.Interfaces;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>
/// The settings of a page the account chose for itself. A page cascades it so each row can say
/// that it no longer follows the server, and offer to follow it again.
/// </summary>
public sealed class SettingOverrides(
    IReadOnlyList<SettingOverrideDto> choices,
    Func<SettingOverrideDto, Task> followServer,
    Guid? libraryId = null)
{
    /// <summary>The choice behind a row, or null when the setting follows the server.</summary>
    public SettingOverrideDto? Find(string settingId) =>
        choices.FirstOrDefault(choice =>
            SettingIds.Of(choice.Section, choice.Name) == settingId && IsInScope(choice, libraryId));

    /// <summary>One choice a page knows about on its own, or null when the setting follows the server.</summary>
    public static SettingOverrides? For(bool chosen, SettingOverrideDto choice, Func<Task> followServer) =>
        chosen ? new SettingOverrides([choice], _ => followServer()) : null;

    /// <summary>Same page with the choices of this device, which win over the ones of the account.</summary>
    public SettingOverrides WithDevice(DeviceSoundSettings sound, AudioPlayerSettingsDto account)
    {
        var onDevice = sound.ToOverrides(account, choices);
        return new SettingOverrides(
            [.. onDevice, .. choices.Where(choice => !onDevice.Any(own => own.Section == choice.Section && own.Name == choice.Name))],
            followServer,
            libraryId);
    }

    public bool HasAny(params IEnumerable<string> sections) =>
        choices.Any(choice => sections.Contains(choice.Section) && IsInScope(choice, libraryId));

    public Task FollowServerAsync(SettingOverrideDto choice) => followServer(choice);

    /// <summary>Null when the server cannot tell: rows then show no mark.</summary>
    public static async Task<SettingOverrides?> LoadAsync(
        IUserPreferencesService service,
        Func<SettingOverrideDto, Task> followServer,
        Guid? libraryId = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await service.GetSettingOverridesAsync(cancellationToken) is { } choices
                ? new SettingOverrides(choices, followServer, libraryId)
                : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return null;
        }
    }

    private static bool IsInScope(SettingOverrideDto choice, Guid? libraryId) =>
        choice.LibraryId == (choice.Section == InheritedSettingsSectionNames.TrackSelection ? libraryId : null);
}
