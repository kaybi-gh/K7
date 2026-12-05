using System.Diagnostics.CodeAnalysis;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Users;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>
/// Readable, localized names for the built-in accounts (guest and public share visitor),
/// whose stored user names are technical identifiers.
/// </summary>
public static class SystemUserLabel
{
    /// <summary>Localized name of a built-in account, or null for a regular user.</summary>
    public static string? ForUser(UserDto user, IStringLocalizer<SharedResource> localizer) =>
        user.Role == Roles.ShareVisitor ? localizer["PublicShareUser"].Value
        : user.IsGuest ? localizer["Guest"].Value
        : null;

    /// <summary>Localized name when it is the one of a built-in account, the name itself otherwise.</summary>
    [return: NotNullIfNotNull(nameof(name))]
    public static string? ForName(string? name, IStringLocalizer<SharedResource> localizer) => name switch
    {
        SystemUsers.ShareVisitorUserName => localizer["PublicShareUser"].Value,
        Roles.Guest => localizer["Guest"].Value,
        _ => name
    };
}
