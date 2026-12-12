using K7.Clients.MAUI.Services.Authentication.TokenStore;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.MAUI.Data;

/// <summary>
/// Creates the OpenIddict token SQLite schema off the UI thread. Solo restore awaits
/// <see cref="Ready"/> before the token endpoint so it does not race the schema creation.
/// </summary>
internal static class OpenIddictDbBootstrap
{
    private static readonly Lock Gate = new();
    private static bool _started;

    public static Task Ready { get; private set; } = Task.CompletedTask;

    public static void Start(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        lock (Gate)
        {
            if (_started)
                return;

            _started = true;
            Ready = Initialize(services);
        }
    }

    private static async Task Initialize(IServiceProvider services)
    {
        try
        {
            await services.GetRequiredService<K7TokenDatabase>().EnsureStarted();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"K7 MAUI - OpenIddictDbBootstrap failed: {ex}");
        }
    }
}
