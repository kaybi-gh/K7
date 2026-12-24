namespace K7.Server.Domain.Common;

/// <summary>Compares the version an app sent with the version of the server.</summary>
public static class ClientAppVersion
{
    private const int MaxLength = 64;

    /// <summary>The version without the commit hash of the build. Null when there is none.</summary>
    public static string? Normalize(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
            return null;

        var trimmed = version.Split('+', 2)[0].Trim();
        if (trimmed.Length == 0)
            return null;

        return trimmed.Length > MaxLength ? trimmed[..MaxLength] : trimmed;
    }

    /// <summary>
    /// An app that sends no version predates the field, so it is outdated. A version that cannot
    /// be read (a local build) is not reported.
    /// </summary>
    public static bool IsOutdated(string? appVersion, string? serverVersion)
    {
        if (Normalize(appVersion) is null)
            return true;

        return TryParse(appVersion, out var app)
            && TryParse(serverVersion, out var server)
            && app < server;
    }

    private static bool TryParse(string? value, out Version version)
    {
        version = new Version(0, 0, 0);
        var number = Normalize(value)?.TrimStart('v', 'V').Split('-', 2)[0];
        if (!Version.TryParse(number, out var parsed))
            return false;

        version = new Version(parsed.Major, parsed.Minor, Math.Max(parsed.Build, 0));
        return true;
    }
}
