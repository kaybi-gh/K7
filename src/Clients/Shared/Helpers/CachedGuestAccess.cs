using K7.Clients.Shared.Interfaces;
using K7.Shared;
using K7.Shared.Dtos;

namespace K7.Clients.Shared.Helpers;

/// <summary>
/// Reads the last fetched <see cref="ServerInfoDto.GuestEnabled"/> from device storage.
/// Null when the device has not cached server-info yet.
/// </summary>
public static class CachedGuestAccess
{
    public static bool? TryGetEnabled(IDeviceStorageService storage)
    {
        ArgumentNullException.ThrowIfNull(storage);

        return ServerInfoJson.TryParse(storage.Get(PreferenceKeys.SERVER_INFO))?.GuestEnabled;
    }
}
