using K7.Server.Application.Features.Scrobbling.Commands.CreateUserScrobblerAccount;
using K7.Server.Application.Features.Scrobbling.Commands.UpdateUserScrobblerAccount;
using K7.Shared.Dtos.Scrobbling;

namespace K7.Server.Application.UnitTests.Features.Scrobbling;

[TestFixture]
public class ScrobbleWebhookValidatorTests
{
    [TestCase("http://yamtrack:8000/webhook/jellyfin/token", null, true)]
    [TestCase("https://example.com/hook", "put", true)]
    [TestCase("https://example.com/hook", "POST", true)]
    [TestCase("https://example.com/hook", "GET", false)]
    [TestCase("https://example.com/hook", "DELETE", false)]
    [TestCase("file:///etc/passwd", null, false)]
    [TestCase("/hook", null, false)]
    [TestCase(null, null, false)]
    public void Create_ShouldCheckUrlAndMethod_WhenWebhook(string? url, string? method, bool expected)
    {
        var command = new CreateUserScrobblerAccountCommand(new CreateUserScrobblerAccountRequest
        {
            Provider = "Webhook",
            Url = url,
            Method = method
        });

        new CreateUserScrobblerAccountCommandValidator().Validate(command).IsValid.Should().Be(expected);
    }

    [Test]
    public void Create_ShouldNotAskForUrl_WhenListenBrainz()
    {
        var command = new CreateUserScrobblerAccountCommand(new CreateUserScrobblerAccountRequest
        {
            Provider = "ListenBrainz",
            Token = "token"
        });

        new CreateUserScrobblerAccountCommandValidator().Validate(command).IsValid.Should().BeTrue();
    }

    [TestCase(null, null, true)]
    [TestCase("http://192.168.1.20/hook", "PUT", true)]
    [TestCase("ftp://example.com", null, false)]
    [TestCase("", null, false)]
    [TestCase(null, "DELETE", false)]
    public void Update_ShouldCheckOnlyWhatChanges(string? url, string? method, bool expected)
    {
        var command = new UpdateUserScrobblerAccountCommand(
            Guid.NewGuid(), new UpdateUserScrobblerAccountRequest { Url = url, Method = method });

        new UpdateUserScrobblerAccountCommandValidator().Validate(command).IsValid.Should().Be(expected);
    }
}
