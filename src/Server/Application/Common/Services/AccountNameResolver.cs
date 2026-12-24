using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Entities.Users;

namespace K7.Server.Application.Common.Services;

/// <summary>
/// The names of accounts as the server shows them: the display name, else the user name of the
/// identity store, else its email (<see cref="LocalUserDisplayNameHelper"/>). Always in a batch,
/// so a list asks the identity store at most twice whatever its length. An account that no
/// longer exists has no entry: the client then says it is unknown.
/// </summary>
public sealed class AccountNameResolver(IApplicationDbContext context, IIdentityService identityService)
{
    /// <summary>The names of the accounts of <paramref name="userIds"/>, read from the database.</summary>
    public async Task<IReadOnlyDictionary<Guid, string>> ResolveAsync(
        IEnumerable<Guid> userIds, CancellationToken cancellationToken = default)
    {
        var ids = userIds.Distinct().ToList();
        if (ids.Count == 0)
            return new Dictionary<Guid, string>();

        var rows = await context.Users
            .AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.DisplayName, u.IdentityUserId })
            .ToListAsync(cancellationToken);
        var users = rows.Select(u => new User { Id = u.Id, DisplayName = u.DisplayName, IdentityUserId = u.IdentityUserId }).ToList();
        return await ResolveAsync(users, cancellationToken);
    }

    /// <summary>The names of accounts already loaded.</summary>
    public async Task<IReadOnlyDictionary<Guid, string>> ResolveAsync(
        IReadOnlyList<User> users, CancellationToken cancellationToken = default)
    {
        var names = await LocalUserDisplayNameHelper.ResolveManyAsync(identityService, users, cancellationToken);

        // The helper says "?" when nothing names the account: the client words that itself.
        return names.Where(entry => entry.Value != "?").ToDictionary(entry => entry.Key, entry => entry.Value);
    }

    /// <summary>
    /// The accounts of <paramref name="scope"/> whose shown name contains <paramref name="search"/>. User
    /// names live in the identity store, out of reach of a query on the lists.
    /// </summary>
    public async Task<List<Guid>> SearchAsync(IQueryable<User> scope, string search, CancellationToken cancellationToken = default)
    {
        var rows = await scope
            .AsNoTracking()
            .Select(u => new { u.Id, u.DisplayName, u.IdentityUserId })
            .ToListAsync(cancellationToken);
        var names = await ResolveAsync(
            rows.Select(u => new User { Id = u.Id, DisplayName = u.DisplayName, IdentityUserId = u.IdentityUserId }).ToList(),
            cancellationToken);
        return names
            .Where(n => n.Value.Contains(search, StringComparison.OrdinalIgnoreCase))
            .Select(n => n.Key)
            .ToList();
    }

    /// <summary>The name of one account, null when it no longer exists or nothing names it.</summary>
    public async Task<string?> ResolveOneAsync(Guid userId, CancellationToken cancellationToken = default) =>
        (await ResolveAsync([userId], cancellationToken)).GetValueOrDefault(userId);

    /// <summary>The accounts a request names: its author, the accounts waiting for it and the one that decided.</summary>
    public static IEnumerable<Guid> AccountsOf(MediaRequest request)
    {
        yield return request.UserId;
        foreach (var participant in request.Participants)
            yield return participant.UserId;
        if (request.DecidedByUserId is { } decider)
            yield return decider;
    }
}
