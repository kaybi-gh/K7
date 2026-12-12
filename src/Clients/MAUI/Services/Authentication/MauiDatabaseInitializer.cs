namespace K7.Clients.MAUI.Services.Authentication;

/// <summary>
/// Reserved MAUI scoped init hook. The OpenIddict token schema is created from
/// <c>MauiSessionBootstrap.EnsureHeavyWorkAsync</c> after first paint (or headless EnsureReady).
/// </summary>
public class MauiDatabaseInitializer : IMauiInitializeScopedService
{
    public void Initialize(IServiceProvider services)
    {
    }
}
