using System.Security.Claims;
using K7.Server.Application.Common.Interfaces;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace K7.Server.Infrastructure.Database.Context.Identity;

/// <summary>
/// Refuses the accounts an administrator turned off or their owner closed, for every sign-in
/// (password, two-factor, external provider, tokens) and for the cookies already issued.
/// </summary>
public class K7SignInManager : SignInManager<ApplicationUser>
{
    private readonly IApplicationDbContext _context;

    public K7SignInManager(
        UserManager<ApplicationUser> userManager,
        IHttpContextAccessor contextAccessor,
        IUserClaimsPrincipalFactory<ApplicationUser> claimsFactory,
        IOptions<IdentityOptions> optionsAccessor,
        ILogger<SignInManager<ApplicationUser>> logger,
        IAuthenticationSchemeProvider schemes,
        IUserConfirmation<ApplicationUser> confirmation,
        IApplicationDbContext context)
        : base(userManager, contextAccessor, claimsFactory, optionsAccessor, logger, schemes, confirmation)
    {
        _context = context;
    }

    public override async Task<bool> CanSignInAsync(ApplicationUser user) =>
        await base.CanSignInAsync(user) && !await IsTurnedOffAsync(user);

    // Runs each time a cookie is validated again (SecurityStampValidatorOptions.ValidationInterval).
    public override async Task<ApplicationUser?> ValidateSecurityStampAsync(ClaimsPrincipal? principal)
    {
        var user = await base.ValidateSecurityStampAsync(principal);
        return user is not null && await CanSignInAsync(user) ? user : null;
    }

    // Unlike the authenticator code, the base method signs in without calling CanSignInAsync.
    public override async Task<SignInResult> TwoFactorRecoveryCodeSignInAsync(string recoveryCode)
    {
        var user = await GetTwoFactorAuthenticationUserAsync();
        if (user is not null && !await CanSignInAsync(user))
            return SignInResult.NotAllowed;

        return await base.TwoFactorRecoveryCodeSignInAsync(recoveryCode);
    }

    /// <summary>
    /// True when the account is turned off and the password is right. Identity answers "not allowed"
    /// before it reads the password: without this check, the sign-in page would tell anyone the state
    /// of an account. Wrong passwords count for the lockout, as for any account.
    /// </summary>
    public async Task<bool> IsOwnerOfTurnedOffAccountAsync(string userName, string password)
    {
        var user = await UserManager.FindByNameAsync(userName);
        if (user is null || !await IsTurnedOffAsync(user) || await UserManager.IsLockedOutAsync(user))
            return false;

        if (await UserManager.CheckPasswordAsync(user, password))
            return true;

        await UserManager.AccessFailedAsync(user);
        return false;
    }

    // An identity without a K7 user yet (first setup, first external sign-in) is not turned off.
    private Task<bool> IsTurnedOffAsync(ApplicationUser user) =>
        _context.Users
            .AsNoTracking()
            .AnyAsync(
                u => u.IdentityUserId == user.Id && (!u.IsActive || u.DeletedAt != null),
                Context.RequestAborted);
}
