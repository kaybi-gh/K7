namespace K7.Server.Domain.Constants;

/// <summary>OAuth grant types of K7 on top of the standard ones, accepted by <c>/connect/token</c>.</summary>
public static class K7GrantTypes
{
    /// <summary>
    /// Guest sign-in of the native clients: no credential, the token is issued for the Guest
    /// account while it is active. The web client signs guests in on the welcome page instead.
    /// </summary>
    public const string Guest = "urn:k7:params:oauth:grant-type:guest";
}
