using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Shared;
using Microsoft.AspNetCore.Components.Authorization;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>
/// Whose page snapshot it is (My space, Explore). The device only remembers the last account
/// where accounts are picked from a list (the apps, the profile screen): a browser signed in
/// with a password never wrote it, and nothing was ever kept there. The session says who is
/// signed in.
/// </summary>
public static class DeviceSnapshotUser
{
    public static async Task<string?> ReadAsync(
        IDeviceStorageService deviceStorage,
        AuthenticationStateProvider authenticationState)
    {
        var remembered = deviceStorage.Get(PreferenceKeys.LAST_ACTIVE_USER_ID);
        if (!string.IsNullOrEmpty(remembered))
            return remembered;

        try
        {
            var state = await authenticationState.GetAuthenticationStateAsync();
            return AuthIdentity.GetUserId(state.User);
        }
        catch
        {
            return null;
        }
    }
}
