using K7.Shared.Interfaces;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>Names of the accounts as the administration pages show them, by id.</summary>
public static class UserNames
{
    /// <summary>Empty when the server does not answer: the pages then do without the names.</summary>
    public static async Task<Dictionary<Guid, string>> LoadAsync(IUserAdminService users, IStringLocalizer<SharedResource> localizer)
    {
        try
        {
            return (await users.GetUsersAsync()).ToDictionary(
                u => u.Id,
                u => SystemUserLabel.ForUser(u, localizer) ?? u.UserName ?? u.Email ?? "");
        }
        catch
        {
            return [];
        }
    }
}
