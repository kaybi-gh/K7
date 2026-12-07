namespace K7.Server.Application.Common.Interfaces;

/// <summary>
/// Encrypts a secret the server has to keep and give back to another service, such as the key
/// of a Radarr instance, so the database does not hold it as plain text.
/// </summary>
public interface ISecretProtector
{
    string Protect(string secret);

    /// <summary>Returns the secret. A value that was never protected is returned as it is.</summary>
    string Unprotect(string protectedSecret);
}
