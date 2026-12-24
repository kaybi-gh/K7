using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Constants;
using K7.Server.Infrastructure.Configuration;
using K7.Server.Infrastructure.Database.Context.Data;
using K7.Server.Web.Components.Account;
using K7.Server.Web.Infrastructure;
using K7.Server.Web.OpenSubsonic;
using K7.Server.Web.Services;
using K7.Shared;
using K7.Shared.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using OpenIddict.Validation.AspNetCore;
using Serilog;

namespace K7.Server.Web;

public static class DependencyInjection
{
    public static IServiceCollection AddWebServices(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddMemoryCache();

        var configPath = configuration.GetValue<string>("Paths:Config") ?? "config";
        var keysPath = Path.Combine(configPath, "dataprotection-keys");
        services.AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
            .SetApplicationName("K7");

        var forceHttps = configuration.GetValue<bool?>("Security:ForceHttps") ?? true;
        var cookieSecurePolicy = forceHttps ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;

        services.AddAntiforgery(options =>
        {
            options.HeaderName = "X-XSRF-TOKEN";
            options.Cookie.Name = forceHttps ? "__Host-X-XSRF-TOKEN" : ".K7.Antiforgery";
            // Lax: Android Chrome Custom Tabs open authorize as a cross-site top-level
            // navigation from the app. Strict can drop the antiforgery cookie on the
            // subsequent sign-in / 2FA POSTs and surface as HTTP 500.
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = cookieSecurePolicy;
        });

        services.Configure<ForwardedHeadersOptions>(options =>
        {
            var knownProxies = configuration.GetSection("Security:KnownProxies").Get<string[]>();
            var trustPrivateProxies = configuration.GetValue<bool?>("Security:TrustPrivateProxies") ?? true;
            ForwardedHeadersKnownProxies.Configure(
                options,
                knownProxies,
                trustPrivateProxies,
                environment.IsDevelopment());
        });

        services.AddK7RateLimiting();
        services.AddK7ResponseCompression();

        var authenticationBuilder = services.AddAuthentication(options =>
        {
            options.DefaultScheme = IdentityConstants.ApplicationScheme;
            options.DefaultSignInScheme = IdentityConstants.ApplicationScheme;
        });
        authenticationBuilder.AddIdentityCookies();
        authenticationBuilder.AddScheme<AuthenticationSchemeOptions, EphemeralStreamTokenAuthenticationHandler>(
            EphemeralStreamTokenDefaults.AuthenticationScheme, _ => { });
        authenticationBuilder.AddScheme<ApiKeyAuthenticationOptions, ApiKeyAuthenticationHandler>(
            ApiKeyAuthenticationDefaults.AuthenticationScheme, null);
        authenticationBuilder.AddScheme<AuthenticationSchemeOptions, ShareSessionAuthenticationHandler>(
            ShareSessionDefaults.AuthenticationScheme, _ => { });

        services.ConfigureApplicationCookie(options =>
            ApplicationCookieOptions.Configure(options, cookieSecurePolicy));
        ApplicationCookieOptions.ConfigureTwoFactorCookies(services, cookieSecurePolicy);

        services.AddAuthorization(options =>
        {
            options.AddPolicy(Policies.GuestOrAbove, policy =>
            {
                policy.AuthenticationSchemes.Add(IdentityConstants.ApplicationScheme);
                policy.AuthenticationSchemes.Add(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
                policy.AuthenticationSchemes.Add(ApiKeyAuthenticationDefaults.AuthenticationScheme);
                policy.RequireRole(Roles.Guest, Roles.User, Roles.Administrator);
            });

            options.AddPolicy(Policies.UserOrAbove, policy =>
            {
                policy.AuthenticationSchemes.Add(IdentityConstants.ApplicationScheme);
                policy.AuthenticationSchemes.Add(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
                policy.AuthenticationSchemes.Add(ApiKeyAuthenticationDefaults.AuthenticationScheme);
                policy.RequireRole(Roles.User, Roles.Administrator);
            });

            options.AddPolicy(Policies.AdminOnly, policy =>
            {
                policy.AuthenticationSchemes.Add(IdentityConstants.ApplicationScheme);
                policy.AuthenticationSchemes.Add(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
                policy.AuthenticationSchemes.Add(ApiKeyAuthenticationDefaults.AuthenticationScheme);
                policy.RequireRole(Roles.Administrator);
            });

            options.AddPolicy(Policies.StreamAccess, policy =>
            {
                policy.AuthenticationSchemes.Add(IdentityConstants.ApplicationScheme);
                policy.AuthenticationSchemes.Add(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
                policy.AuthenticationSchemes.Add(EphemeralStreamTokenDefaults.AuthenticationScheme);
                policy.AuthenticationSchemes.Add(ApiKeyAuthenticationDefaults.AuthenticationScheme);
                // Share visitors play through the same stream endpoints, limited to the
                // files of their shares by the scope requirement.
                policy.AuthenticationSchemes.Add(ShareSessionDefaults.AuthenticationScheme);
                policy.RequireRole(Roles.Guest, Roles.User, Roles.Administrator, Roles.ShareVisitor);
                policy.AddRequirements(new ShareStreamScopeRequirement());
            });

            // Public share endpoints: only the visitor session cookie is accepted.
            options.AddPolicy(Policies.ShareAccess, policy =>
            {
                policy.AuthenticationSchemes.Add(ShareSessionDefaults.AuthenticationScheme);
                policy.RequireRole(Roles.ShareVisitor);
            });

            options.AddPolicy(Policies.PeerAccess, policy =>
            {
                policy.AuthenticationSchemes.Add(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
                policy.RequireClaim("scope", Domain.Constants.FederationScopes.Peer);
            });
        });

        services.AddDatabaseDeveloperPageExceptionFilter();
        services.AddScoped<IUser, CurrentUser>();
        services.AddScoped<IShareVisitorContext, ShareVisitorContext>();
        services.AddScoped<IAuthorizationHandler, ShareStreamScopeHandler>();
        services.AddSingleton<INotificationServerInfo, NotificationServerInfo>();
        services.AddScoped<OpenSubsonicAuthenticator>();
        services.AddSingleton<IPlaybackProgressNotifier, PlaybackProgressNotifier>();
        services.AddSingleton<INowPlayingNotifier, NowPlayingNotifier>();
        services.AddSingleton<IMusicSessionNotifier, MusicSessionNotifier>();
        services.AddSingleton<IUserRatingNotifier, UserRatingNotifier>();
        services.AddSingleton<IMediaRequestNotifier, MediaRequestNotifier>();
        services.AddSingleton<IUserVideoPlayerSettingsNotifier, UserVideoPlayerSettingsNotifier>();
        services.AddSingleton<IUserCustomNavNotifier, UserCustomNavNotifier>();
        services.AddSingleton<IUserAppearanceNotifier, UserAppearanceNotifier>();
        services.AddSingleton<IUserHomeLayoutNotifier, UserHomeLayoutNotifier>();
        services.AddSingleton<IUserCardPagesNotifier, UserCardPagesNotifier>();
        services.AddSingleton<LibraryEventSender>();
        services.AddSingleton<MediaNotificationBatcher>();
        services.AddSingleton<ILibraryNotifier, LibraryNotifier>();
        services.AddSingleton<IBackgroundTaskNotifier, BackgroundTaskNotifier>();
        services.AddSingleton<IFederationNotifier, FederationNotifier>();
        services.AddSingleton<IClientErrorReporter, ServerSideErrorReporter>();
        services.AddSingleton<IAdminStreamAudience, AdminStreamAudience>();
        services.AddHostedService<AdminStreamNotifier>();
        services.AddHostedService<ServerMetricsWarmupService>();
        services.AddHostedService<AdminMetricsNotifier>();
        services.AddHostedService<EphemeralStreamTokenCleanupService>();
        services.AddHostedService<ScrobbleQueueHostedService>();
        services.AddHostedService<StreamSessionCleanupService>();
        services.AddHostedService<MediaShareCleanupService>();
        services.AddHostedService<DiagnosticReportCleanupService>();

        services.AddScoped<K7DialogService>();
        services.AddScoped<IK7DialogService>(sp => sp.GetRequiredService<K7DialogService>());
        services.AddScoped<K7SnackbarService>();
        services.AddScoped<IK7Snackbar>(sp => sp.GetRequiredService<K7SnackbarService>());
        services.AddScoped<ISpatialNavService, SpatialNavService>();
        services.AddScoped<ISoftKeyboardService, NoOpSoftKeyboardService>();
        services.AddScoped<SoftKeyboardJsBridge>();
        services.AddScoped<IWindowsStreamFetchJsBridge, NoOpWindowsStreamFetchJsBridge>();
        services.AddSingleton<IDeviceStorageService, NoOpDeviceStorageService>();
        services.AddScoped<MediaCardContextMenuService>();
        services.AddScoped<IMediaCardContextMenuService>(sp => sp.GetRequiredService<MediaCardContextMenuService>());
        services.AddSignalR();
        services.AddHttpContextAccessor();
        services.AddScoped<IdentityUserAccessor>();
        services.AddScoped<IdentityRedirectManager>();
        services.AddScoped<AuthenticationStateProvider, IdentityRevalidatingAuthenticationStateProvider>();

        services.AddHealthChecks()
            .AddDbContextCheck<ApplicationDbContext>();

        services.AddExceptionHandler<CustomExceptionHandler>();
        services.AddRazorComponents()
            .AddInteractiveServerComponents()
            .AddInteractiveWebAssemblyComponents()
            .AddAuthenticationStateSerialization(options => options.SerializeAllClaims = true);
        services.AddLocalization(options => options.ResourcesPath = "Resources");
        services.AddScoped<ThemeService>();

        // Customise default API behaviour
        services.Configure<ApiBehaviorOptions>(options =>
            options.SuppressModelStateInvalidFilter = true);

        services.AddEndpointsApiExplorer();

        services.ConfigureHttpJsonOptions(x => K7JsonSerializerOptions.Configure(x.SerializerOptions));

        return services;
    }

    public static IServiceCollection ConfigureCors(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddCors(options =>
        {
            options.AddDefaultPolicy(policy =>
            {
                var origins = configuration.GetSection("Cors:Origins").Get<string[]>();

                if (origins is { Length: > 0 })
                {
                    policy.WithOrigins(origins);
                }
                else if (environment.IsDevelopment())
                {
                    policy.SetIsOriginAllowed(origin =>
                    {
                        if (string.IsNullOrWhiteSpace(origin))
                            return false;

                        return Uri.TryCreate(origin, UriKind.Absolute, out var uri) && uri.IsLoopback;
                    });
                }
                else
                {
                    policy.SetIsOriginAllowed(_ => false);
                }

                policy.AllowAnyMethod()
                      .AllowAnyHeader()
                      .WithExposedHeaders(
                          HlsPlaybackHintHeaders.SegmentWaitMs,
                          HlsPlaybackHintHeaders.TranscodeActive,
                          HlsPlaybackHintHeaders.Congestion,
                          PagingHeaders.TotalCount);
            });
        });

        return services;
    }

    public static void ConfigureSerilog(this IConfiguration configuration)
    {
        var configuredLogDirectory = configuration.GetValue<string>("Paths:Logs")!;
        var logFilePath = Path.Combine(configuredLogDirectory, "log-.log");
        var loggerConfig = new LoggerConfiguration()
            .ReadFrom.Configuration(configuration)
            .WriteTo.File(logFilePath, rollOnFileSizeLimit: true, fileSizeLimitBytes: 1000000, rollingInterval: RollingInterval.Day)
            .WriteTo.Console();

        if (!string.IsNullOrWhiteSpace(configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
        {
            loggerConfig.WriteTo.OpenTelemetry();
        }

        Log.Logger = loggerConfig.CreateLogger();
    }
}
