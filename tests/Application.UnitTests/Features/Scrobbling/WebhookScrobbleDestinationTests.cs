using System.Net;
using System.Net.Sockets;
using System.Text;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Notifications.Services;
using K7.Server.Application.Features.Scrobbling.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Notifications;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Settings;
using K7.Server.Infrastructure.ExternalServices;
using K7.Server.Infrastructure.ExternalServices.Scrobbling;
using K7.Shared.Dtos.Scrobbling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MockQueryable.NSubstitute;

namespace K7.Server.Application.UnitTests.Features.Scrobbling;

/// <summary>The registered HTTP clients against a server on loopback, which stands for the local network.</summary>
[TestFixture]
public class WebhookScrobbleDestinationTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    private ServiceProvider _services = null!;
    private OneAnswerServer _server = null!;

    [SetUp]
    public void SetUp()
    {
        _services = new ServiceCollection().AddLogging().AddExternalServices().BuildServiceProvider();
        _server = new OneAnswerServer();
    }

    [TearDown]
    public void TearDown()
    {
        _server.Dispose();
        _services.Dispose();
    }

    [Test]
    public async Task TestAsync_ShouldReachLocalNetwork_WhenAdministrator()
    {
        var result = await TestAsync(_server.Url, Roles.Administrator);

        result.Should().Be(ScrobbleSendResult.Ok());
        _server.Requests.Should().ContainSingle().Which.Should().StartWith("POST /hook ");
    }

    [TestCase("127.0.0.1")]
    [TestCase("localhost")]
    [TestCase("[::ffff:127.0.0.1]")]
    public async Task TestAsync_ShouldRefuseLocalNetwork_WhenUser(string host)
    {
        var result = await TestAsync($"http://{host}:{_server.Port}/hook", Roles.User);

        result.Success.Should().BeFalse();
        result.ErrorCode.Should().Be(ScrobbleErrorCodes.LocalNetworkRefused);
        _server.Requests.Should().BeEmpty();
    }

    [Test]
    public async Task TestAsync_ShouldReachLocalNetwork_WhenUserAndSettingOn()
    {
        var result = await TestAsync(_server.Url, Roles.User, """{"AllowUserLocalWebhooks":true}""");

        result.Success.Should().BeTrue();
    }

    [Test]
    public async Task TestAsync_ShouldRefuseMetadataAddress_WhenAdministrator()
    {
        var result = await TestAsync("http://169.254.169.254/latest/meta-data/", Roles.Administrator);

        result.ErrorCode.Should().Be(ScrobbleErrorCodes.AddressRefused);
    }

    [Test]
    public async Task TestAsync_ShouldReportStatusWithoutBody_WhenServiceFails()
    {
        _server.Answer = "HTTP/1.1 404 Not Found\r\nContent-Length: 6\r\nConnection: close\r\n\r\nsecret";

        var result = await TestAsync(_server.Url, Roles.Administrator);

        result.Should().Be(ScrobbleSendResult.Fail("HTTP 404"));
    }

    [Test]
    public async Task TestAsync_ShouldNotFollowRedirect()
    {
        _server.Answer = "HTTP/1.1 307 Temporary Redirect\r\nLocation: /other\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";

        var result = await TestAsync(_server.Url, Roles.Administrator);

        result.Error.Should().Be("HTTP 307");
        _server.Requests.Should().ContainSingle();
    }

    [Test]
    public async Task TestAsync_ShouldNotDescribeTransportError_WhenNothingAnswers()
    {
        var url = _server.Url;
        _server.Dispose();

        var result = await TestAsync(url, Roles.Administrator);

        result.ErrorCode.Should().Be(ScrobbleErrorCodes.Unreachable);
        result.Error.Should().Be("The service did not answer.");
    }

    [TestCase("GET")]
    [TestCase("DELETE")]
    public async Task TestAsync_ShouldNotSend_WhenSavedMethodIsNotAllowed(string method)
    {
        var result = await TestAsync(_server.Url, Roles.Administrator, method: method);

        result.Error.Should().Be(ScrobbleWebhookTarget.InvalidMethodMessage);
        _server.Requests.Should().BeEmpty();
    }

    [Test]
    public async Task TestAsync_ShouldRefuseLocalNetwork_WhenUserAndBetaSeriesPreset()
    {
        var result = await TestAsync(_server.Url, Roles.User, presetId: "betaseries");

        result.ErrorCode.Should().Be(ScrobbleErrorCodes.LocalNetworkRefused);
        _server.Requests.Should().BeEmpty();
    }

    private Task<ScrobbleSendResult> TestAsync(
        string url, string role, string settings = "", string method = "POST", string presetId = "custom")
    {
        var destination = new WebhookScrobbleDestination(
            _services.GetRequiredService<IHttpClientFactory>(),
            new NotificationPayloadRenderer(),
            Access(role, settings),
            NullLogger<WebhookScrobbleDestination>.Instance);
        var account = new UserScrobblerAccount { UserId = UserId, ConfigJson = "" };
        var config = System.Text.Json.JsonSerializer.Serialize(new { url, method, presetId, playTemplate = "{}" });

        return destination.TestAsync(account, config);
    }

    private static ScrobblingAccess Access(string role, string settingsJson)
    {
        var context = Substitute.For<IApplicationDbContext>();
        var users = new List<User> { new() { Id = UserId, IdentityUserId = "identity" } }.BuildMockDbSet();
        var overrides = new List<UserCapabilityOverride>().BuildMockDbSet();
        context.Users.Returns(users);
        context.UserCapabilityOverrides.Returns(overrides);

        var identity = Substitute.For<IIdentityService>();
        identity.GetRolesAsync("identity").Returns([role]);

        var settings = Substitute.For<IServerSettingsService>();
        settings.GetAsync(ServerSettingKeys.Scrobbling, Arg.Any<CancellationToken>()).Returns(settingsJson);

        return new ScrobblingAccess(context, identity, settings);
    }

    /// <summary>Gives the same raw answer to every request and keeps their first lines.</summary>
    private sealed class OneAnswerServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

        public OneAnswerServer()
        {
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = ServeAsync();
        }

        public int Port { get; }
        public string Url => $"http://127.0.0.1:{Port}/hook";
        public string Answer { get; set; } = "HTTP/1.1 204 No Content\r\nConnection: close\r\n\r\n";
        public System.Collections.Concurrent.ConcurrentQueue<string> Requests { get; } = new();

        public void Dispose() => _listener.Dispose();

        private async Task ServeAsync()
        {
            try
            {
                while (true)
                {
                    using var client = await _listener.AcceptTcpClientAsync();
                    var stream = client.GetStream();
                    var buffer = new byte[8192];
                    var read = await stream.ReadAsync(buffer);
                    Requests.Enqueue(Encoding.ASCII.GetString(buffer, 0, read).Split("\r\n")[0]);
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(Answer));
                }
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException or IOException)
            {
                // The test is over.
            }
        }
    }
}
