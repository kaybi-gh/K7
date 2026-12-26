using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Settings;
using K7.Server.Infrastructure.Database.Context.Identity;
using K7.Server.Web.Services;
using K7.Shared.Dtos.Requests;
using K7.Tests.Helpers.Smoke;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace K7.Server.Web.SmokeTests;

/// <summary>
/// End to end: an account turned off by an administrator, or closed by its owner, loses every access,
/// and gets it back once it is turned on again.
/// </summary>
[TestFixture]
[NonParallelizable]
public partial class TurnedOffAccountTests
{
    private const string Password = "Turned-Off-Tests-1!";
    private const string DisabledPage = "/sign-in/disabled";

    private SmokeWebApplicationFactory _factory = null!;
    private WebApplicationFactory<Program> _app = null!;
    private HttpClient _admin = null!;

    [OneTimeSetUp]
    public async Task OneTimeSetUp()
    {
        _factory = new SmokeWebApplicationFactory();
        _app = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IUser>();
            services.AddScoped<IUser, CurrentUser>();

            // Cookies are validated again every minute. The tests do not wait for it.
            services.PostConfigure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero);
        }));

        using (var scope = _app.Services.CreateScope())
        {
            var settings = scope.ServiceProvider.GetRequiredService<IServerSettingsService>();
            await settings.SetAsync(ServerSettingKeys.SetupCompleted, true);
        }

        var admin = await AddAccountAsync(Roles.Administrator);
        _admin = CreateClient();
        (await SignInAsync(_admin, admin.UserName)).Should().Be("/");
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _admin.Dispose();
        _app.Dispose();
        _factory.Dispose();
    }

    [Test]
    public async Task OpenSession_ShouldBeClosed_WhenAnAdministratorTurnsTheAccountOff()
    {
        var account = await AddAccountAsync();
        var browser = CreateClient();
        await SignInAsync(browser, account.UserName);
        (await GetMeAsync(browser)).Should().Be(HttpStatusCode.OK);

        await SetActiveAsync(account, false);

        (await GetMeAsync(browser)).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task OpenSession_ShouldBeClosed_WhenTheAccountWasTurnedOffWithoutANewSecurityStamp()
    {
        // Accounts turned off before the sessions were revoked with them.
        var account = await AddAccountAsync();
        var browser = CreateClient();
        await SignInAsync(browser, account.UserName);

        await UpdateUserAsync(account, user => user.IsActive = false);

        (await GetMeAsync(browser)).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task PasswordSignIn_ShouldShowTheDisabledPage_WhenTheAccountIsTurnedOff()
    {
        var account = await AddAccountAsync();
        await SetActiveAsync(account, false);
        var browser = CreateClient();

        (await SignInAsync(browser, account.UserName)).Should().Be(DisabledPage);

        (await GetMeAsync(browser)).Should().Be(HttpStatusCode.Unauthorized);
    }

    [TestCase("fr", "Ce compte est désactivé")]
    [TestCase("en", "This account is disabled")]
    public async Task DisabledPage_ShouldBeLocalized(string language, string expected)
    {
        var html = await CreateClient().GetStringAsync($"{DisabledPage}?culture={language}&ui-culture={language}");

        WebUtility.HtmlDecode(html).Contains(expected).Should().BeTrue();
    }

    [Test]
    public async Task PasswordSignIn_ShouldNotTellTheAccountIsTurnedOff_WhenThePasswordIsWrong()
    {
        var account = await AddAccountAsync();
        await SetActiveAsync(account, false);

        // Null: the page stays on the form with its usual error.
        (await SignInAsync(CreateClient(), account.UserName, "Wrong-Password-1!")).Should().BeNull();

        using var scope = _app.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var identity = (await userManager.FindByIdAsync(account.IdentityUserId))!;
        (await userManager.GetAccessFailedCountAsync(identity)).Should().Be(1);
    }

    [Test]
    public async Task PasswordSignIn_ShouldWorkAgain_WhenTheAccountIsTurnedOnAgain()
    {
        var account = await AddAccountAsync();
        await SetActiveAsync(account, false);
        await SetActiveAsync(account, true);
        var browser = CreateClient();

        (await SignInAsync(browser, account.UserName)).Should().Be("/");

        (await GetMeAsync(browser)).Should().Be(HttpStatusCode.OK);
    }

    [Test]
    public async Task OwnDeletion_ShouldCloseSessionsAndRefuseSignIn_UntilTheAccountIsTurnedOnAgain()
    {
        var account = await AddAccountAsync();
        var browser = CreateClient();
        var otherBrowser = CreateClient();
        await SignInAsync(browser, account.UserName);
        await SignInAsync(otherBrowser, account.UserName);

        using var request = new HttpRequestMessage(HttpMethod.Delete, "/api/users/me")
        {
            Content = JsonContent.Create(new DeleteAccountRequest { CurrentPassword = Password })
        };
        (await browser.SendAsync(request)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await GetMeAsync(browser)).Should().Be(HttpStatusCode.Unauthorized);
        (await GetMeAsync(otherBrowser)).Should().Be(HttpStatusCode.Unauthorized);
        (await SignInAsync(CreateClient(), account.UserName)).Should().Be(DisabledPage);

        await SetActiveAsync(account, true);

        (await SignInAsync(CreateClient(), account.UserName)).Should().Be("/");
    }

    [Test]
    public async Task ClosedAccount_ShouldBeRefused_WhenOnlyItsDeletionDateIsSet()
    {
        var account = await AddAccountAsync();
        await UpdateUserAsync(account, user => user.DeletedAt = DateTimeOffset.UtcNow);

        (await SignInAsync(CreateClient(), account.UserName)).Should().Be(DisabledPage);
    }

    [TestCase("/sign-in/two-factor", "Input.TwoFactorCode")]
    [TestCase("/sign-in/recovery-code", "Input.RecoveryCode")]
    public async Task SecondFactor_ShouldShowTheDisabledPage_WhenTheAccountIsTurnedOffAfterThePassword(
        string page,
        string codeField)
    {
        var account = await AddAccountAsync();
        var recoveryCode = await EnableTwoFactorAsync(account);
        var browser = CreateClient();
        (await SignInAsync(browser, account.UserName)).Should().StartWith("/sign-in/two-factor");
        await UpdateUserAsync(account, user => user.IsActive = false);

        var target = await PostFormAsync(browser, page, new() { [codeField] = page.EndsWith("code") ? recoveryCode : "123456" });

        target.Should().Be(DisabledPage);
        (await GetMeAsync(browser)).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task ExternalSignIn_ShouldFollowTheStateOfTheAccount()
    {
        var account = await AddAccountAsync();
        using (var scope = _app.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var identity = (await userManager.FindByIdAsync(account.IdentityUserId))!;
            await userManager.AddLoginAsync(identity, new UserLoginInfo("oidc", account.UserName, "oidc"));
        }

        await SetActiveAsync(account, false);
        (await ExternalSignInAsync(account)).IsNotAllowed.Should().BeTrue();

        await SetActiveAsync(account, true);
        (await ExternalSignInAsync(account)).Succeeded.Should().BeTrue();
    }

    [Test]
    public async Task AppPasswordAndApiKey_ShouldFollowTheStateOfTheAccount()
    {
        var account = await AddAccountAsync();
        var (appPassword, apiKey) = await AddKeysAsync(account);
        var subsonicPassword = $"/rest/ping.view?v=1.16.1&c=test&f=json&u={account.UserName}&p={Uri.EscapeDataString(appPassword)}";
        var subsonicKey = $"/rest/ping.view?v=1.16.1&c=test&f=json&apiKey={apiKey}";
        await AssertAccessAsync(true);

        await SetActiveAsync(account, false);
        await AssertAccessAsync(false);

        await SetActiveAsync(account, true);
        await AssertAccessAsync(true);

        async Task AssertAccessAsync(bool allowed)
        {
            var client = CreateClient();
            var status = allowed ? "\"status\":\"ok\"" : "\"status\":\"failed\"";
            (await client.GetStringAsync(subsonicPassword)).Should().Contain(status);
            (await client.GetStringAsync(subsonicKey)).Should().Contain(status);

            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/users/me");
            request.Headers.Add(ApiKeyAuthenticationDefaults.HeaderName, apiKey);
            (await client.SendAsync(request)).StatusCode
                .Should().Be(allowed ? HttpStatusCode.OK : HttpStatusCode.Unauthorized);
        }
    }

    [Test]
    public async Task GuestSession_ShouldFollowTheStateOfTheGuestAccount()
    {
        var guest = await FindGuestAsync();
        await SetActiveAsync(guest, true);
        var browser = CreateClient();

        (await PostFormAsync(browser, "/welcome", [])).Should().Be("/");
        (await GetMeAsync(browser)).Should().Be(HttpStatusCode.OK);

        await SetActiveAsync(guest, false);

        (await GetMeAsync(browser)).Should().Be(HttpStatusCode.Unauthorized);
    }

    private HttpClient CreateClient() => _app.CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        HandleCookies = true,
        BaseAddress = new Uri("https://localhost")
    });

    private static async Task<HttpStatusCode> GetMeAsync(HttpClient client) =>
        (await client.GetAsync("/api/users/me")).StatusCode;

    private static Task<string?> SignInAsync(HttpClient client, string userName, string password = Password) =>
        PostFormAsync(client, "/sign-in", new() { ["Input.Username"] = userName, ["Input.Password"] = password });

    // Posts the form as a browser does, and gives the path it leads to (null when the page stays).
    private static async Task<string?> PostFormAsync(HttpClient client, string page, Dictionary<string, string> fields)
    {
        var html = await client.GetStringAsync(page);
        foreach (var input in HiddenInput().Matches(html).Select(match => match.Value))
        {
            var name = Attribute(input, "name");
            if (name.Length > 0)
                fields.TryAdd(name, Attribute(input, "value"));
        }

        var response = await client.PostAsync(page, new FormUrlEncodedContent(fields));
        if (response.StatusCode != HttpStatusCode.Redirect)
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            return null;
        }

        return new Uri(client.BaseAddress!, response.Headers.Location!).PathAndQuery;
    }

    private static string Attribute(string input, string name) =>
        WebUtility.HtmlDecode(Regex.Match(input, $"\\b{name}=\"([^\"]*)\"").Groups[1].Value);

    private async Task SetActiveAsync(Account account, bool isActive)
    {
        var response = await _admin.PutAsJsonAsync(
            $"/api/users/{account.UserId}/active",
            new ToggleUserActiveRequest { IsActive = isActive });
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    private async Task UpdateUserAsync(Account account, Action<User> update)
    {
        using var scope = _app.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        update(await context.Users.SingleAsync(user => user.Id == account.UserId));
        await context.SaveChangesAsync(CancellationToken.None);
    }

    private async Task<SignInResult> ExternalSignInAsync(Account account)
    {
        using var scope = _app.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext =
            new DefaultHttpContext { RequestServices = scope.ServiceProvider };

        // The call of the OIDC callback.
        return await scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>()
            .ExternalLoginSignInAsync("oidc", account.UserName, isPersistent: true, bypassTwoFactor: true);
    }

    private async Task<string> EnableTwoFactorAsync(Account account)
    {
        using var scope = _app.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var identity = (await userManager.FindByIdAsync(account.IdentityUserId))!;
        await userManager.ResetAuthenticatorKeyAsync(identity);
        await userManager.SetTwoFactorEnabledAsync(identity, true);
        return (await userManager.GenerateNewTwoFactorRecoveryCodesAsync(identity, 1))!.Single();
    }

    private async Task<(string AppPassword, string ApiKey)> AddKeysAsync(Account account)
    {
        using var scope = _app.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var (password, passwordHash) = scope.ServiceProvider.GetRequiredService<IClientAppPasswordService>().GeneratePassword();
        var (key, keyHash, keyPrefix) = scope.ServiceProvider.GetRequiredService<IApiKeyService>().GenerateKey();

        context.ClientAppPasswords.Add(new ClientAppPassword
        {
            Name = "Test player",
            PasswordHash = passwordHash,
            UserId = account.UserId
        });
        context.ApiKeys.Add(new ApiKey
        {
            Name = "Test key",
            KeyHash = keyHash,
            KeyPrefix = keyPrefix,
            Scope = ApiKeyScope.Write,
            CreatedByUserId = account.UserId
        });
        await context.SaveChangesAsync(CancellationToken.None);
        return (password, key);
    }

    private async Task<Account> FindGuestAsync()
    {
        using var scope = _app.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var context = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var identity = (await userManager.FindByNameAsync(Roles.Guest))!;
        var user = await context.Users.SingleAsync(candidate => candidate.IdentityUserId == identity.Id);
        return new Account(user.Id, identity.Id, Roles.Guest);
    }

    private async Task<Account> AddAccountAsync(string role = Roles.User)
    {
        using var scope = _app.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var context = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        var identity = new ApplicationUser { UserName = $"user{Guid.NewGuid():N}" };
        (await userManager.CreateAsync(identity, Password)).Succeeded.Should().BeTrue();
        (await userManager.AddToRoleAsync(identity, role)).Succeeded.Should().BeTrue();

        var user = new User { Id = Guid.NewGuid(), IdentityUserId = identity.Id };
        context.Users.Add(user);
        await context.SaveChangesAsync(CancellationToken.None);
        return new Account(user.Id, identity.Id, identity.UserName);
    }

    [GeneratedRegex("<input[^>]*type=\"hidden\"[^>]*>")]
    private static partial Regex HiddenInput();

    private sealed record Account(Guid UserId, string IdentityUserId, string UserName);
}
