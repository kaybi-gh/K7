using System.Security.Claims;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Infrastructure.Database.Context.Identity;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using Microsoft.AspNetCore.RateLimiting;
using K7.Server.Web.Infrastructure;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace K7.Server.Web.Endpoints.Connect;

public class Token : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        string groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPost("/connect/token", async (HttpContext context,
            [FromServices] UserManager<ApplicationUser> userManager,
            [FromServices] SignInManager<ApplicationUser> signInManager,
            [FromServices] IApplicationDbContext dbContext,
            [FromServices] IOpenIddictApplicationManager applicationManager,
            [FromServices] IOpenIddictAuthorizationManager authorizationManager,
            [FromServices] IOpenIddictScopeManager scopeManager) =>
        {
            var request = context.GetOpenIddictServerRequest() ??
                throw new InvalidOperationException("The OpenID Connect request cannot be retrieved.");

            if (request.GrantType == K7.Server.Domain.Constants.K7GrantTypes.Guest)
            {
                return await SignInGuestAsync(context, request, userManager, dbContext, applicationManager, authorizationManager, scopeManager);
            }

            if (request.IsClientCredentialsGrantType())
            {
                var application = await applicationManager.FindByClientIdAsync(request.ClientId!, context.RequestAborted);
                if (application is null)
                {
                    return Results.Forbid(new AuthenticationProperties(new Dictionary<string, string?>
                    {
                        [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.InvalidClient,
                        [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = "The client application was not found."
                    }), [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
                }

                var permissions = await applicationManager.GetPermissionsAsync(application, context.RequestAborted);
                var allowedScopes = permissions
                    .Where(p => p.StartsWith(Permissions.Prefixes.Scope, StringComparison.Ordinal))
                    .Select(p => p[Permissions.Prefixes.Scope.Length..])
                    .ToHashSet(StringComparer.Ordinal);

                var grantedScopes = request.GetScopes().Where(allowedScopes.Contains).ToArray();
                if (grantedScopes.Length == 0)
                {
                    return Results.Forbid(new AuthenticationProperties(new Dictionary<string, string?>
                    {
                        [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.InvalidScope,
                        [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = "The requested scope is not allowed for this client."
                    }), [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
                }

                var identity = new ClaimsIdentity(TokenValidationParameters.DefaultAuthenticationType);
                identity.SetClaim(Claims.Subject, request.ClientId);

                identity.SetScopes(grantedScopes);
                identity.SetDestinations(static claim => [Destinations.AccessToken]);

                return Results.SignIn(new ClaimsPrincipal(identity),
                    authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
            }

            if (request.IsAuthorizationCodeGrantType() || request.IsRefreshTokenGrantType() || request.IsDeviceCodeGrantType())
            {
                // Récupère les infos stockées dans le token (code d'autorisation ou refresh token)
                var result = await context.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
                if (result.Principal is null)
                {
                    return Results.Forbid(new AuthenticationProperties(new Dictionary<string, string?>
                    {
                        [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.InvalidGrant,
                        [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = "Invalid token."
                    }), [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
                }

                // Récupère l'utilisateur correspondant au token
                var user = await userManager.FindByIdAsync(result.Principal.GetClaim(Claims.Subject)!);
                if (user is null)
                {
                    return Results.Forbid(new AuthenticationProperties(new Dictionary<string, string?>
                    {
                        [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.InvalidGrant,
                        [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = "The token is no longer valid."
                    }), [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
                }

                // Vérifie si l'utilisateur peut toujours se connecter
                if (!await signInManager.CanSignInAsync(user))
                {
                    return Results.Forbid(new AuthenticationProperties(new Dictionary<string, string?>
                    {
                        [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.InvalidGrant,
                        [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = "The user is no longer allowed to sign in."
                    }), [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
                }

                var domainUser = await dbContext.Users
                    .AsNoTracking()
                    .FirstOrDefaultAsync(u => u.IdentityUserId == user.Id, context.RequestAborted);

                if (domainUser is not null && !domainUser.IsActive)
                {
                    return Results.Forbid(new AuthenticationProperties(new Dictionary<string, string?>
                    {
                        [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.InvalidGrant,
                        [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = "The user account has been deactivated."
                    }), [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
                }

                // Crée une nouvelle identité avec les dernières informations utilisateur
                var identity = new ClaimsIdentity(result.Principal.Claims, TokenValidationParameters.DefaultAuthenticationType,
                    Claims.Name, Claims.Role);

                identity.SetClaim(Claims.Subject, await userManager.GetUserIdAsync(user))
                        .SetClaim(Claims.Email, await userManager.GetEmailAsync(user) ?? "")
                        .SetClaim(Claims.Name, await userManager.GetUserNameAsync(user) ?? "")
                        .SetClaim(Claims.PreferredUsername, await userManager.GetUserNameAsync(user) ?? "")
                        .SetClaims(Claims.Role, [.. (await userManager.GetRolesAsync(user))]);

                identity.SetDestinations(GetDestinations);

                return Results.SignIn(new ClaimsPrincipal(identity),
                    authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
            }

            return Results.BadRequest("Unsupported grant type.");
        })
        .WithName(type.Name)
        .WithTags(groupName)
        .RequireRateLimiting(RateLimitingExtensions.AuthPolicy)
        .DisableAntiforgery();
    }

    /// <summary>
    /// Guest sign-in of the native clients. A sign-in only works from an OpenIddict endpoint,
    /// so it is a grant of the token endpoint, not an API route of its own.
    /// </summary>
    private static async Task<IResult> SignInGuestAsync(
        HttpContext context,
        OpenIddictRequest request,
        UserManager<ApplicationUser> userManager,
        IApplicationDbContext dbContext,
        IOpenIddictApplicationManager applicationManager,
        IOpenIddictAuthorizationManager authorizationManager,
        IOpenIddictScopeManager scopeManager)
    {
        var guestUser = await userManager.FindByNameAsync(K7.Server.Domain.Constants.Roles.Guest);
        var guestDomainUser = guestUser is null
            ? null
            : await dbContext.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.IdentityUserId == guestUser.Id, context.RequestAborted);

        if (guestUser is null || guestDomainUser is null || !guestDomainUser.IsActive)
        {
            return Results.Forbid(new AuthenticationProperties(new Dictionary<string, string?>
            {
                [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.AccessDenied,
                [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = "Guest access is disabled on this server."
            }), [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
        }

        var identity = new ClaimsIdentity(TokenValidationParameters.DefaultAuthenticationType, Claims.Name, Claims.Role);
        identity.SetClaim(Claims.Subject, await userManager.GetUserIdAsync(guestUser))
                .SetClaim(Claims.Name, await userManager.GetUserNameAsync(guestUser))
                .SetClaims(Claims.Role, [.. (await userManager.GetRolesAsync(guestUser))]);

        identity.SetScopes(Scopes.OpenId, Scopes.Profile, Scopes.Email, "api");
        identity.SetResources(await scopeManager.ListResourcesAsync(identity.GetScopes(), context.RequestAborted).ToListAsync(context.RequestAborted));

        var application = string.IsNullOrEmpty(request.ClientId)
            ? null
            : await applicationManager.FindByClientIdAsync(request.ClientId, context.RequestAborted);
        await DeviceSessionAuthorization.CreateAsync(
            authorizationManager,
            identity,
            await userManager.GetUserIdAsync(guestUser),
            application is null ? null : await applicationManager.GetIdAsync(application, context.RequestAborted),
            AuthorizationTypes.AdHoc,
            context.RequestAborted);

        identity.SetDestinations(GetDestinations);

        return Results.SignIn(new ClaimsPrincipal(identity),
            authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    private static IEnumerable<string> GetDestinations(Claim claim)
    {
        // Note: by default, claims are NOT automatically included in the access and identity tokens.
        // To allow OpenIddict to serialize them, you must attach them a destination, that specifies
        // whether they should be included in access tokens, in identity tokens or in both.

        switch (claim.Type)
        {
            case Claims.Name or Claims.PreferredUsername:
                yield return Destinations.AccessToken;

                if (claim.Subject!.HasScope(Scopes.Profile))
                    yield return Destinations.IdentityToken;

                yield break;

            case Claims.Email:
                yield return Destinations.AccessToken;

                if (claim.Subject!.HasScope(Scopes.Email))
                    yield return Destinations.IdentityToken;

                yield break;

            case Claims.Role:
                yield return Destinations.AccessToken;

                if (claim.Subject!.HasScope(Scopes.Roles))
                    yield return Destinations.IdentityToken;

                yield break;

            // Never include the security stamp in the access and identity tokens, as it's a secret value.
            case "AspNet.Identity.SecurityStamp": yield break;

            default:
                yield return Destinations.AccessToken;
                yield break;
        }
    }
}
