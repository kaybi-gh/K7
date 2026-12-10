namespace K7.Server.Application.Common.Interfaces;

/// <summary>
/// Encrypts a secret the server has to keep and give back to another service, such as the key
/// of a Radarr instance, so the database does not hold it as plain text.
/// </summary>
public interface ISecretProtector
{
    string Protect(string secret);

    /// <summary>
    /// Returns the secret. A value this protector did not write (never protected, or protected
    /// with keys the server no longer has) is lost: it comes back empty, to be typed again.
    /// </summary>
    string Unprotect(string protectedSecret);
}
