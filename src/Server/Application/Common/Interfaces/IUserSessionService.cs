namespace K7.Server.Application.Common.Interfaces;

public interface IUserSessionService
{
    Task RevokeAuthorizationAsync(string? authorizationId, CancellationToken cancellationToken = default);

    Task RevokeUserSessionsAsync(
        string identityUserId,
        string? keepAuthorizationId,
        bool refreshCallerCookie,
        CancellationToken cancellationToken = default);
}
