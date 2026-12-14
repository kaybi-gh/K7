namespace K7.Clients.Shared.Helpers;

/// <summary>
/// Server for an unattended <c>AotProfileTour</c> run, such as the Android NativeAOT check in CI.
/// A build with <c>-p:K7TourServer=URL</c> bakes <c>K7_TOUR_SERVER</c> into the APK: the app then
/// skips the native server setup and signs in as guest, so the tour starts without anyone on the
/// device. Unset in every normal build.
/// </summary>
public static class TourServer
{
    public const string EnvironmentVariable = "K7_TOUR_SERVER";

    /// <summary>The absolute http(s) URL from <c>K7_TOUR_SERVER</c>, or null when unset or invalid.</summary>
    public static string? Url
    {
        get
        {
            var value = Environment.GetEnvironmentVariable(EnvironmentVariable)?.Trim();
            if (string.IsNullOrEmpty(value)
                || !Uri.TryCreate(value, UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return null;
            }

            return value.TrimEnd('/');
        }
    }

    public static bool IsSet => Url is not null;

    /// <summary>
    /// <c>K7_TOUR_SIGNIN=account</c> (<c>-p:K7TourSignIn=account</c>): sign in through the device
    /// link, approved by CI as the dedicated tour account, instead of as guest.
    /// </summary>
    public static bool UsesAccount =>
        IsSet && string.Equals(Environment.GetEnvironmentVariable("K7_TOUR_SIGNIN")?.Trim(), "account", StringComparison.OrdinalIgnoreCase);

    /// <summary>K7-Startup marker that hands the device code to the CI approval script.</summary>
    public static string DeviceCodeMarker(string userCode) => "TourServer-device-code-" + userCode;
}
