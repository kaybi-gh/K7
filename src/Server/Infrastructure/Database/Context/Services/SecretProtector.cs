using System.Security.Cryptography;
using System.Text;
using K7.Server.Application.Common.Interfaces;
using Microsoft.AspNetCore.DataProtection;

namespace K7.Server.Infrastructure.Database.Context.Services;

public sealed class SecretProtector(IDataProtectionProvider dataProtectionProvider) : ISecretProtector
{
    private const string Prefix = "k7dp:";
    private readonly IDataProtector _protector = dataProtectionProvider.CreateProtector("K7.Secrets.v1");

    public string Protect(string secret) =>
        string.IsNullOrEmpty(secret)
            ? secret
            : Prefix + Convert.ToBase64String(_protector.Protect(Encoding.UTF8.GetBytes(secret)));

    public string Unprotect(string protectedSecret)
    {
        if (string.IsNullOrEmpty(protectedSecret) || !protectedSecret.StartsWith(Prefix, StringComparison.Ordinal))
            return protectedSecret;

        try
        {
            return Encoding.UTF8.GetString(_protector.Unprotect(Convert.FromBase64String(protectedSecret[Prefix.Length..])));
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            // The keys of the server changed: the secret is lost and has to be typed again.
            return string.Empty;
        }
    }
}
