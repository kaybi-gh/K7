using K7.Server.Application.Common.Interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace K7.Server.Infrastructure.Database.Context.Identity;

public class UserSessionService : IUserSessionService
{
    private readonly IOpenIddictAuthorizationManager _authorizations;
    private readonly IOpenIddictTokenManager _tokens;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly ILogger<UserSessionService> _logger;

    public UserSessionService(
        IOpenIddictAuthorizationManager authorizations,
        IOpenIddictTokenManager tokens,
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        ILogger<UserSessionService> logger)
    {
        _authorizations = authorizations;
        _tokens = tokens;
        _userManager = userManager;
        _signInManager = signInManager;
        _logger = logger;
    }

    public async Task RevokeAuthorizationAsync(string? authorizationId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(authorizationId))
            return;

        var authorization = await _authorizations.FindByIdAsync(authorizationId, cancellationToken);
        if (authorization is null)
            return;

        await RevokeAuthorizationCoreAsync(authorization, authorizationId, cancellationToken);
        _logger.LogInformation("Revoked authorization {AuthorizationId}", authorizationId);
    }

    public async Task RevokeUserSessionsAsync(
        string identityUserId,
        string? keepAuthorizationId,
        bool refreshCallerCookie,
        CancellationToken cancellationToken = default)
    {
        var authorizations = await ToListAsync(_authorizations.FindBySubjectAsync(identityUserId, cancellationToken));

        foreach (var authorization in authorizations)
        {
            var id = await _authorizations.GetIdAsync(authorization, cancellationToken);
            if (!string.IsNullOrEmpty(keepAuthorizationId) && id == keepAuthorizationId)
                continue;

            await RevokeAuthorizationCoreAsync(authorization, id, cancellationToken);
        }

        // Buffered first: Npgsql cannot run the revoke update while the token reader is open.
        foreach (var token in await ToListAsync(_tokens.FindBySubjectAsync(identityUserId, cancellationToken)))
        {
            var authorizationId = await _tokens.GetAuthorizationIdAsync(token, cancellationToken);
            if (!string.IsNullOrEmpty(keepAuthorizationId) && authorizationId == keepAuthorizationId)
                continue;

            await _tokens.TryRevokeAsync(token, cancellationToken);
        }

        var user = await _userManager.FindByIdAsync(identityUserId);
        if (user is null)
            return;

        await _userManager.UpdateSecurityStampAsync(user);
        if (refreshCallerCookie)
            await _signInManager.RefreshSignInAsync(user);

        _logger.LogInformation(
            "Revoked sessions for identity user {IdentityUserId} keep {KeepAuthorizationId}",
            identityUserId,
            keepAuthorizationId);
    }

    private async Task RevokeAuthorizationCoreAsync(
        object authorization,
        string? authorizationId,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(authorizationId))
        {
            foreach (var token in await ToListAsync(_tokens.FindByAuthorizationIdAsync(authorizationId, cancellationToken)))
                await _tokens.TryRevokeAsync(token, cancellationToken);
        }

        var status = await _authorizations.GetStatusAsync(authorization, cancellationToken);
        if (!string.Equals(status, Statuses.Valid, StringComparison.Ordinal))
            return;

        await _authorizations.TryRevokeAsync(authorization, cancellationToken);
    }

    private static async Task<List<object>> ToListAsync(IAsyncEnumerable<object> source)
    {
        var items = new List<object>();
        await foreach (var item in source)
            items.Add(item);

        return items;
    }
}
