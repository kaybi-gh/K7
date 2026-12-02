using Microsoft.Extensions.Logging;
using OpenIddict.Abstractions;
using OpenIddict.Validation;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace K7.Server.Infrastructure.Database.Context.Oidc;

public sealed class RejectRevokedAuthorizationHandler : IOpenIddictValidationHandler<OpenIddictValidationEvents.ProcessAuthenticationContext>
{
    private readonly IOpenIddictAuthorizationManager _authorizations;
    private readonly ILogger<RejectRevokedAuthorizationHandler> _logger;

    public RejectRevokedAuthorizationHandler(
        IOpenIddictAuthorizationManager authorizations,
        ILogger<RejectRevokedAuthorizationHandler> logger)
    {
        _authorizations = authorizations;
        _logger = logger;
    }

    public async ValueTask HandleAsync(OpenIddictValidationEvents.ProcessAuthenticationContext context)
    {
        if (context.AccessTokenPrincipal is null)
            return;

        var authorizationId = context.AccessTokenPrincipal.GetAuthorizationId();
        if (string.IsNullOrEmpty(authorizationId))
            return;

        var authorization = await _authorizations.FindByIdAsync(authorizationId, context.CancellationToken);
        if (authorization is null)
        {
            _logger.LogInformation("Rejected token whose authorization {AuthorizationId} is gone", authorizationId);
            context.Reject(Errors.InvalidToken, "The session is no longer valid.");
            return;
        }

        var status = await _authorizations.GetStatusAsync(authorization, context.CancellationToken);
        if (string.Equals(status, Statuses.Valid, StringComparison.Ordinal))
            return;

        _logger.LogInformation(
            "Rejected token whose authorization {AuthorizationId} is {Status}",
            authorizationId,
            status);
        context.Reject(Errors.InvalidToken, "The session is no longer valid.");
    }
}
