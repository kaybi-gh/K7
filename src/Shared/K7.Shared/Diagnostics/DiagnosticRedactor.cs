using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace K7.Shared.Diagnostics;

/// <summary>
/// Replaces secrets and identifying tokens with stable HMAC labels.
/// The same value and key always produce the same label. The key never belongs in an archive.
/// </summary>
public static partial class DiagnosticRedactor
{
    public static string Redact(string? text, string? key)
    {
        if (string.IsNullOrEmpty(text))
            return text ?? "";

        var result = text;
        result = BearerPattern().Replace(result, match => Token("bearer", match.Value, key));
        result = SecretPattern().Replace(result, match => match.Groups[1].Value + Token("secret", match.Groups[2].Value, key));
        result = QueryPattern().Replace(result, match => match.Groups[1].Value + Token("secret", match.Groups[2].Value, key));
        result = UserPattern().Replace(result, match => match.Groups[1].Value + Token("user", match.Groups[2].Value, key));
        result = EmailPattern().Replace(result, match => Token("email", match.Value, key));
        result = GuidPattern().Replace(result, match => Token("id", Guid.Parse(match.Value).ToString("N"), key));
        result = Ipv4Pattern().Replace(result, match => Token("ip", match.Value, key));
        result = Ipv6Pattern().Replace(result, match => Token("ip", match.Value, key));
        result = WindowsUserPattern().Replace(result, match => match.Groups[1].Value + Token("user", match.Groups[2].Value, key));
        result = UnixHomePattern().Replace(result, match => match.Groups[1].Value + Token("user", match.Groups[2].Value, key));
        return result;
    }

    public static string Token(string kind, string value, string? key)
    {
        if (string.IsNullOrEmpty(key))
            return kind + "-redacted";

        var payload = Encoding.UTF8.GetBytes(kind + "\n" + value);
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), payload);
        return kind + "-" + Convert.ToHexString(hash.AsSpan(0, 4)).ToLowerInvariant();
    }

    [GeneratedRegex(@"\bBearer\s+[A-Za-z0-9\-._~+/]+=*", RegexOptions.IgnoreCase)]
    private static partial Regex BearerPattern();

    [GeneratedRegex(@"\b((?:password|pwd|client_secret|api_key|apisecret|secret)\s*[=:]\s*[""']?)([^""'\s&;,]+)", RegexOptions.IgnoreCase)]
    private static partial Regex SecretPattern();

    [GeneratedRegex(@"([?&](?:token|access_token|api_key|client_secret|password|secret)=)([^&#\s]+)", RegexOptions.IgnoreCase)]
    private static partial Regex QueryPattern();

    [GeneratedRegex(@"\b((?:user\s*id|username|uid)\s*=\s*)([^;\s]+)", RegexOptions.IgnoreCase)]
    private static partial Regex UserPattern();

    [GeneratedRegex(@"\b[A-Z0-9._%+\-]+@[A-Z0-9.\-]+\.[A-Z]{2,}\b", RegexOptions.IgnoreCase)]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@"\b[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\b")]
    private static partial Regex GuidPattern();

    [GeneratedRegex(@"\b(?:(?:25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|1?\d?\d)\b")]
    private static partial Regex Ipv4Pattern();

    [GeneratedRegex(@"\b(?:(?:[0-9a-f]{1,4}:){7}[0-9a-f]{1,4}|(?:[0-9a-f]{1,4}:){1,7}:|(?:[0-9a-f]{1,4}:){1,6}:[0-9a-f]{1,4}|(?:[0-9a-f]{1,4}:){1,5}(?::[0-9a-f]{1,4}){1,2}|(?:[0-9a-f]{1,4}:){1,4}(?::[0-9a-f]{1,4}){1,3}|(?:[0-9a-f]{1,4}:){1,3}(?::[0-9a-f]{1,4}){1,4}|(?:[0-9a-f]{1,4}:){1,2}(?::[0-9a-f]{1,4}){1,5}|[0-9a-f]{1,4}:(?::[0-9a-f]{1,4}){1,6}|:(?::[0-9a-f]{1,4}){1,7})\b", RegexOptions.IgnoreCase)]
    private static partial Regex Ipv6Pattern();

    [GeneratedRegex(@"([A-Za-z]:\\Users\\)([^\\/\s]+)")]
    private static partial Regex WindowsUserPattern();

    [GeneratedRegex(@"(/(?:home|Users)/)([^/\s]+)")]
    private static partial Regex UnixHomePattern();
}
