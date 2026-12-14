using System.Net;
using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Settings;
using K7.Server.Infrastructure.Database.Context.Identity;
using K7.Tests.Helpers.Smoke;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Server.Web.SmokeTests;

/// <summary>
/// The native clients sign in as guest with the K7 guest grant of <c>/connect/token</c>
/// (the web client goes through the server-rendered welcome page instead).
/// </summary>
[TestFixture]
[NonParallelizable]
public class GuestLoginTests
{
    private SmokeWebApplicationFactory _factory = null!;

    [OneTimeSetUp]
    public async Task OneTimeSetUp()
    {
        _factory = new SmokeWebApplicationFactory();

        using var scope = _factory.Services.CreateScope();
        var settings = scope.ServiceProvider.GetRequiredService<IServerSettingsService>();
        await settings.SetAsync(ServerSettingKeys.SetupCompleted, true);
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _factory.Dispose();
    }

    [Test]
    public async Task GuestGrant_ShouldReturnGuestAccessToken_WhenGuestIsActive()
    {
        await SetGuestActiveAsync(true);

        var response = await RequestGuestTokenAsync();
        var body = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        using var document = JsonDocument.Parse(body);
        var accessToken = document.RootElement.GetProperty("access_token").GetString();
        accessToken.Should().NotBeNullOrEmpty();
        ReadClaim(accessToken!, "role").Should().Be(Roles.Guest);
    }

    [Test]
    public async Task GuestGrant_ShouldBeRefused_WhenGuestIsInactive()
    {
        await SetGuestActiveAsync(false);

        var response = await RequestGuestTokenAsync();
        var body = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, body);
        using var document = JsonDocument.Parse(body);
        document.RootElement.GetProperty("error").GetString().Should().Be("access_denied");
        document.RootElement.TryGetProperty("access_token", out _).Should().BeFalse();
    }

    private Task<HttpResponseMessage> RequestGuestTokenAsync()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });

        return client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = K7GrantTypes.Guest,
            ["client_id"] = "k7-native"
        }));
    }

    private async Task SetGuestActiveAsync(bool active)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var context = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var guest = (await userManager.FindByNameAsync(Roles.Guest))!;
        var user = await context.Users.SingleAsync(u => u.IdentityUserId == guest.Id);
        user.IsActive = active;
        await context.SaveChangesAsync(CancellationToken.None);
    }

    private static string? ReadClaim(string accessToken, string name)
    {
        var payload = accessToken.Split('.')[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + ((4 - (payload.Length % 4)) % 4), '=');

        using var document = JsonDocument.Parse(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
        return document.RootElement.TryGetProperty(name, out var value) ? value.ToString() : null;
    }
}
