using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Common;

public static class UserCapabilityEvaluator
{
    public static async Task<string> GetRoleAsync(
        IApplicationDbContext context,
        IIdentityService identityService,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var identityUserId = await context.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.IdentityUserId)
            .FirstOrDefaultAsync(cancellationToken);

        if (string.IsNullOrEmpty(identityUserId))
            return Roles.Guest;

        var roles = await identityService.GetRolesAsync(identityUserId);
        return roles?.FirstOrDefault() ?? Roles.Guest;
    }

    public static async Task<bool> HasAsync(
        IApplicationDbContext context,
        IIdentityService identityService,
        Guid userId,
        Capability capability,
        CancellationToken cancellationToken = default)
    {
        var role = await GetRoleAsync(context, identityService, userId, cancellationToken);
        return await HasForRoleAsync(context, userId, role, capability, cancellationToken);
    }

    /// <summary>
    /// The accounts of <paramref name="users"/> that have the capability, by the rule of
    /// <see cref="HasAsync"/>, in a fixed number of queries.
    /// </summary>
    public static async Task<HashSet<Guid>> FilterAsync(
        IApplicationDbContext context,
        IIdentityService identityService,
        IQueryable<User> users,
        Capability capability,
        CancellationToken cancellationToken = default)
    {
        var accounts = await users
            .AsNoTracking()
            .Select(u => new
            {
                u.Id,
                u.IdentityUserId,
                Override = context.UserCapabilityOverrides
                    .Where(o => o.UserId == u.Id && o.Capability == capability)
                    .Select(o => (bool?)o.Enabled)
                    .FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        var roles = await identityService.GetRolesAsync(accounts
            .Where(a => a.Override is null && !string.IsNullOrEmpty(a.IdentityUserId))
            .Select(a => a.IdentityUserId!));

        return accounts
            .Where(a => a.Override ?? DefaultCapabilities.ForRole(RoleOf(a.IdentityUserId)).Contains(capability))
            .Select(a => a.Id)
            .ToHashSet();

        string RoleOf(string? identityUserId) =>
            (string.IsNullOrEmpty(identityUserId) ? null : roles.GetValueOrDefault(identityUserId)?.FirstOrDefault()) ?? Roles.Guest;
    }

    public static async Task<bool> HasForRoleAsync(
        IApplicationDbContext context,
        Guid userId,
        string role,
        Capability capability,
        CancellationToken cancellationToken = default)
    {
        var overrideEnabled = await context.UserCapabilityOverrides
            .AsNoTracking()
            .Where(o => o.UserId == userId && o.Capability == capability)
            .Select(o => (bool?)o.Enabled)
            .FirstOrDefaultAsync(cancellationToken);

        if (overrideEnabled is not null)
            return overrideEnabled.Value;

        return DefaultCapabilities.ForRole(role).Contains(capability);
    }
}
