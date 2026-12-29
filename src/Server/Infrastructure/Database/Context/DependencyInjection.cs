using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using K7.Server.Application.Common.Configuration;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Interfaces;
using K7.Server.Infrastructure.Configuration;
using K7.Server.Infrastructure.Database.Context.Data;
using K7.Server.Infrastructure.Database.Context.Data.Interceptors;
using K7.Server.Infrastructure.Database.Context.Identity;
using K7.Server.Infrastructure.Database.Context.Notifications;
using K7.Server.Infrastructure.Database.Context.Oidc;
using K7.Server.Infrastructure.Database.Context.Services;
using K7.Shared.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using OpenIddict.Abstractions;
using OpenIddict.Client;
using OpenIddict.Validation;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace K7.Server.Infrastructure.Database.Context;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructureServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<ISaveChangesInterceptor, AuditableEntityInterceptor>();
        // Before the events are collected: a dropped portrait takes its event along.
        services.AddScoped<ISaveChangesInterceptor, PersonPortraitInterceptor>();
        services.AddScoped<ISaveChangesInterceptor, DispatchDomainEventsInterceptor>();

        services.AddSingleton<SqliteWalInterceptor>();

        services.AddDbContext<ApplicationDbContext>((sp, options) =>
        {
            options.AddInterceptors(sp.GetServices<ISaveChangesInterceptor>());
            var isDevelopment = sp.GetRequiredService<IHostEnvironment>().IsDevelopment();
            var databaseConfiguration = sp.GetRequiredService<IOptions<DatabaseConfiguration>>().Value;
            options.ConfigureDbContext(databaseConfiguration, isDevelopment);
            if (databaseConfiguration.Provider.Equals("sqlite", StringComparison.OrdinalIgnoreCase))
            {
                options.AddInterceptors(sp.GetRequiredService<SqliteWalInterceptor>());
                options.AddInterceptors(new SqliteFoldDiacriticsInterceptor());
            }
            options.UseOpenIddict();
            // Splitting is chosen per query with AsSplitQuery() where the cartesian product hurts;
            // the remaining single queries are intentional, so the generic reminder is noise.
            options.ConfigureWarnings(w => w.Ignore(
                RelationalEventId.OptionalDependentWithoutIdentifyingPropertyWarning,
                RelationalEventId.MultipleCollectionIncludeWarning));
        });

        services.AddIdentityCore<ApplicationUser>(options =>
        {
            options.Password.RequireDigit = PasswordPolicy.RequireDigit;
            options.Password.RequiredLength = PasswordPolicy.RequiredLength;
            options.Password.RequireNonAlphanumeric = PasswordPolicy.RequireNonAlphanumeric;
            options.Password.RequireUppercase = PasswordPolicy.RequireUppercase;
            options.Password.RequireLowercase = PasswordPolicy.RequireLowercase;
            options.Password.RequiredUniqueChars = PasswordPolicy.RequiredUniqueChars;
            options.Lockout.AllowedForNewUsers = true;
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            options.SignIn.RequireConfirmedEmail = false;
            options.User.RequireUniqueEmail = false;
        })
        .AddSignInManager<K7SignInManager>()
        .AddRoles<IdentityRole>()
        .AddEntityFrameworkStores<ApplicationDbContext>()
        .AddDefaultTokenProviders();

        services.Configure<SecurityStampValidatorOptions>(options =>
        {
            options.ValidationInterval = TimeSpan.FromMinutes(1);
        });

        services.AddScoped<IUserValidator<ApplicationUser>, OptionalUniqueEmailUserValidator>();

        services.AddSingleton<IEmailSender<ApplicationUser>, IdentityNoOpEmailSender>();

        var authConfiguration = configuration.GetSection("Authentication").Get<AuthenticationConfiguration>()!;
        var pathsConfiguration = configuration.GetSection("Paths").Get<PathsConfiguration>()!;
        var oidcKeysPath = Path.Combine(pathsConfiguration.Config, "openiddict-keys");
        var forceHttps = configuration.GetValue<bool?>("Security:ForceHttps") ?? true;

        services.AddOpenIddict()
            .AddCore(options =>
            {
                options.UseEntityFrameworkCore()
                       .UseDbContext<ApplicationDbContext>();
            })
            .AddServer(options =>
            {
                options.SetAuthorizationEndpointUris("connect/authorize")
                       .SetTokenEndpointUris("connect/token")
                       .SetUserInfoEndpointUris("connect/userinfo")
                       .SetEndSessionEndpointUris("connect/logout")
                       .SetDeviceAuthorizationEndpointUris("connect/device")
                       .SetEndUserVerificationEndpointUris("connect/verify");

                options.AllowAuthorizationCodeFlow()
                       .AllowRefreshTokenFlow()
                       .AllowDeviceAuthorizationFlow()
                       .AllowClientCredentialsFlow()
                       .AllowCustomFlow(K7.Server.Domain.Constants.K7GrantTypes.Guest)
                       .RequireProofKeyForCodeExchange();

                options.SetAccessTokenLifetime(TimeSpan.FromHours(1))
                       .SetRefreshTokenLifetime(TimeSpan.FromDays(7))
                       .SetIdentityTokenLifetime(TimeSpan.FromMinutes(30));

                options.RegisterScopes("api", Scopes.OpenId, Scopes.Email, Scopes.Profile, Scopes.Roles, Scopes.OfflineAccess, K7.Server.Domain.Constants.FederationScopes.Peer);

                options.AddEncryptionCertificate(LoadOrCreateCertificate(
                           Path.Combine(oidcKeysPath, "encryption-certificate.pfx"),
                           "CN=K7 OpenIddict Server Encryption Certificate"))
                       .AddSigningCertificate(LoadOrCreateCertificate(
                           Path.Combine(oidcKeysPath, "signing-certificate.pfx"),
                           "CN=K7 OpenIddict Server Signing Certificate"));

                // Access tokens are signed JWTs: validation is a signature check instead of an RSA
                // decryption on every request. Refresh tokens and codes stay encrypted, and tokens
                // issued encrypted before this change still validate with the encryption certificate.
                options.DisableAccessTokenEncryption();

                options.UseAspNetCore()
                       .EnableAuthorizationEndpointPassthrough()
                       .EnableEndSessionEndpointPassthrough()
                       .EnableTokenEndpointPassthrough()
                       .EnableUserInfoEndpointPassthrough()
                       .EnableEndUserVerificationEndpointPassthrough()
                       .EnableStatusCodePagesIntegration();

                if (!forceHttps)
                {
                    options.UseAspNetCore()
                           .DisableTransportSecurityRequirement();
                }

                options.AddEventHandler<ExtractTokenRequestContext>(builder =>
                {
                    builder.UseInlineHandler(static context =>
                    {
                        // The "scope" parameter is uncalled for for grant_type=authorization_code
                        // requests. To ensure OpenIddict won't reject token requests containing a
                        // "scope" parameter, this parameter is removed from the request instance.
                        if (context.Request is not null && context.Request.IsAuthorizationCodeGrantType())
                        {
                            context.Request.RemoveParameter(Parameters.Scope);
                        }

                        return ValueTask.CompletedTask;
                    });

                    builder.SetOrder(int.MaxValue);
                });
            })
            .AddClient(options =>
            {
                options.AddEncryptionCertificate(LoadOrCreateCertificate(
                           Path.Combine(oidcKeysPath, "client-encryption-certificate.pfx"),
                           "CN=K7 OpenIddict Client Encryption Certificate"))
                       .AddSigningCertificate(LoadOrCreateCertificate(
                           Path.Combine(oidcKeysPath, "client-signing-certificate.pfx"),
                           "CN=K7 OpenIddict Client Signing Certificate"));

                options.UseSystemNetHttp();

                if (authConfiguration.Oidc.Enabled)
                {
                    options.AllowAuthorizationCodeFlow();

                    options.UseAspNetCore()
                           .EnableStatusCodePagesIntegration()
                           .EnableRedirectionEndpointPassthrough();

                    if (!forceHttps)
                    {
                        options.UseAspNetCore()
                               .DisableTransportSecurityRequirement();
                    }

                    var oidcRegistration = new OpenIddictClientRegistration()
                    {
                        ProviderName = "oidc",
                        ProviderDisplayName = authConfiguration.Oidc.DisplayName,
                        Issuer = new Uri(authConfiguration.Oidc.Authority),
                        ClientId = authConfiguration.Oidc.ClientId,
                        ClientSecret = authConfiguration.Oidc.ClientSecret,
                        RedirectUri = new Uri("api/authentication/callback/login/oidc", UriKind.Relative),
                        PostLogoutRedirectUri = new Uri("api/authentication/callback/logout/oidc", UriKind.Relative),
                        ResponseTypes = { OpenIdConnectResponseType.Code },
                        Scopes = { Scopes.OpenId, Scopes.Email, Scopes.Profile }
                    };

                    foreach (var scope in authConfiguration.Oidc.Scopes.Split(",", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                    {
                        oidcRegistration.Scopes.Add(scope);
                    }

                    options.AddRegistration(oidcRegistration);
                }
            })
            .AddValidation(options =>
            {
                options.UseLocalServer();
                options.UseAspNetCore();
                options.AddEventHandler<OpenIddictValidationEvents.ProcessAuthenticationContext>(builder =>
                {
                    builder.UseScopedHandler<RejectRevokedAuthorizationHandler>();
                });
            });

        services.AddScoped<IApplicationDbContext>(provider => provider.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IDatabaseFileLocator, DatabaseFileLocator>();

        services.AddScoped<ApplicationDbContextInitializer>();


        services.AddSingleton(TimeProvider.System);
        services.AddTransient<IIdentityService, IdentityService>();
        services.AddScoped<IUserSessionService, UserSessionService>();
        services.AddScoped<IDeviceSessionBinder, DeviceSessionBinder>();
        services.AddScoped<IServerSettingsService, ServerSettingsService>();
        services.AddScoped<IPasswordPolicyService, PasswordPolicyService>();
        services.AddScoped<IUserSettingsService, UserSettingsService>();
        services.AddScoped<ISharedProfileSettingsService, SharedProfileSettingsService>();
        services.AddScoped<ISetupService, SetupService>();
        services.AddSingleton<ISetupTokenProvider, SetupTokenProvider>();
        services.AddSingleton<IPeerUrlGuard, PeerUrlGuard>();
        services.AddScoped<IApiKeyService, ApiKeyService>();
        services.AddSingleton<IClientAppPasswordService, ClientAppPasswordService>();
        services.AddSingleton<IScrobbleConfigProtector, ScrobbleConfigProtector>();
        services.AddSingleton<ISecretProtector, SecretProtector>();
        services.AddSingleton<IDatabaseCapabilities, DatabaseCapabilities>();

        // Notification providers
        services.AddKeyedSingleton<INotificationProvider, WebhookNotificationProvider>(NotificationProviderType.Webhook);

        return services;
    }

    private static void ConfigureDbContext(this DbContextOptionsBuilder options, DatabaseConfiguration databaseConfiguration, bool isDevelopment)
    {
        var connectionString = databaseConfiguration.BuildConnectionString(isDevelopment);
        Guard.Against.Null(connectionString, message: $"Database {databaseConfiguration.Provider} connection string is empty.");

        switch (databaseConfiguration.Provider.ToLowerInvariant())
        {
            case "postgres":
                options.UseNpgsql(connectionString!, x => x
                    .MigrationsAssembly(DatabaseProvider.Postgres.Assembly));
                if (isDevelopment)
                    options.EnableSensitiveDataLogging();
                break;

            case "sqlite":
                options.UseSqlite(connectionString!, x => x
                    .MigrationsAssembly(DatabaseProvider.Sqlite.Assembly));
                break;

            default:
                throw new Exception($"Unsupported database provider: {databaseConfiguration.Provider}");
        }
    }

    private static string BuildConnectionString(this DatabaseConfiguration databaseConfiguration, bool isDevelopment)
    {
        return databaseConfiguration.Provider.ToLowerInvariant() switch
        {
            "postgres" => BuildPostgresConnectionString(databaseConfiguration, isDevelopment),
            "sqlite" => $"Data Source={databaseConfiguration.Name}.db",
            _ => throw new Exception($"Unsupported database provider: {databaseConfiguration.Provider}")
        };
    }

    private static string BuildPostgresConnectionString(DatabaseConfiguration databaseConfiguration, bool isDevelopment)
    {
        var errorDetail = isDevelopment ? "Include Error Detail=true;" : string.Empty;
        return $"User ID={databaseConfiguration.UserID};Password={databaseConfiguration.Password};Server={databaseConfiguration.Server};Port={databaseConfiguration.Port};Database={databaseConfiguration.Name};{errorDetail}Maximum Pool Size={databaseConfiguration.MaxPoolSize};Timeout=30;";
    }

    private static X509Certificate2 LoadOrCreateCertificate(string path, string subject)
    {
        if (File.Exists(path))
            return X509CertificateLoader.LoadPkcs12FromFile(path, null);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(subject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, critical: true));
        var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddYears(2));
        var pfxBytes = certificate.Export(X509ContentType.Pfx);
        File.WriteAllBytes(path, pfxBytes);
        return X509CertificateLoader.LoadPkcs12(pfxBytes, null);
    }
}
