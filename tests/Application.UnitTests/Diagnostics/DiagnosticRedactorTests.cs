using K7.Shared.Diagnostics;

namespace K7.Server.Application.UnitTests.Diagnostics;

public class DiagnosticRedactorTests
{
    private const string Key = "test-key";

    [Test]
    public void Redact_ShouldReplaceBearerToken()
    {
        var redacted = DiagnosticRedactor.Redact("Authorization: Bearer abc.def-123", Key);

        redacted.Should().NotContain("abc.def-123");
        redacted.Should().Contain("bearer-");
    }

    [Test]
    public void Redact_ShouldReplacePasswordAndQuerySecret()
    {
        var redacted = DiagnosticRedactor.Redact(
            "Password=s3cret User ID=kaybi; url?token=abc123&x=1",
            Key);

        redacted.Should().NotContain("s3cret");
        redacted.Should().NotContain("kaybi");
        redacted.Should().NotContain("abc123");
        redacted.Should().Contain("x=1");
        redacted.Should().Contain("secret-");
        redacted.Should().Contain("user-");
    }

    [Test]
    public void Redact_ShouldReplaceEmailIpAndPaths()
    {
        var redacted = DiagnosticRedactor.Redact(
            "mail a@b.co ip 10.1.2.3 v6 2001:db8::1 win C:\\Users\\Kaybi\\logs unix /home/kaybi/media",
            Key);

        redacted.Should().NotContain("a@b.co");
        redacted.Should().NotContain("10.1.2.3");
        redacted.Should().NotContain("2001:db8::1");
        redacted.Should().NotContain("Kaybi");
        redacted.Should().NotContain("/home/kaybi");
        redacted.Should().Contain("email-");
        redacted.Should().Contain("ip-");
        redacted.Should().Contain("C:\\Users\\user-");
        redacted.Should().Contain("/home/user-");
    }

    [Test]
    public void Redact_ShouldHashGuidsWithTheSameLabelAsToken()
    {
        var id = Guid.Parse("2625322e-7e9b-4ae4-b812-87ec3e366018");
        var redacted = DiagnosticRedactor.Redact("session " + id, Key);

        redacted.Should().Be("session " + DiagnosticRedactor.Token("id", id.ToString("N"), Key));
    }

    [Test]
    public void Redact_ShouldKeepAThreePartVersion()
    {
        var redacted = DiagnosticRedactor.Redact("version 1.18.0", Key);

        redacted.Should().Contain("1.18.0");
    }

    [Test]
    public void Token_ShouldStayStable_ForTheSameValueAndKey()
    {
        var first = DiagnosticRedactor.Token("path", @"C:\Users\Kaybi", Key);
        var second = DiagnosticRedactor.Token("path", @"C:\Users\Kaybi", Key);
        var other = DiagnosticRedactor.Token("path", @"C:\Users\Other", Key);

        first.Should().Be(second);
        first.Should().NotBe(other);
    }

    [Test]
    public void Token_ShouldNotMatchAcrossKeys()
    {
        var first = DiagnosticRedactor.Token("ip", "10.0.0.1", Key);
        var second = DiagnosticRedactor.Token("ip", "10.0.0.1", "other-key");

        first.Should().NotBe(second);
    }
}
