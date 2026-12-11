using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using K7.Clients.Shared.Services.Diagnostics;
using K7.Clients.Shared.UI.Components.Discovery;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace K7.Clients.ComponentTests.Discovery;

/// <summary>Each code a refused request comes back with is said with its own sentence.</summary>
[TestFixture]
public class MediaRequestRefusalTests
{
    private IStringLocalizer<MediaRequestFlow> _localizer = null!;

    [SetUp]
    public void SetUp()
    {
        _localizer = Substitute.For<IStringLocalizer<MediaRequestFlow>>();
        _localizer[Arg.Any<string>()].Returns(call => new LocalizedString(call.Arg<string>(), call.Arg<string>()));
    }

    [TestCase(MediaRequestErrorCodes.AlreadyInCatalog, "ErrorAlreadyInCatalog")]
    [TestCase(MediaRequestErrorCodes.AlreadyRequested, "ErrorAlreadyRequested")]
    [TestCase(MediaRequestErrorCodes.QuotaExceeded, "ErrorQuotaExceeded")]
    [TestCase(MediaRequestErrorCodes.NotAllowed, "ErrorNotAllowed")]
    [TestCase(MediaRequestErrorCodes.NotAllowedWholeSerie, "ErrorNotAllowedWholeSerie")]
    [TestCase(MediaRequestErrorCodes.NotAllowedFollow, "ErrorNotAllowedFollow")]
    [TestCase(MediaRequestErrorCodes.NotAllowedProfile, "ErrorNotAllowedProfile")]
    [TestCase(MediaRequestErrorCodes.RequestsOff, "ErrorRequestsOff")]
    [TestCase(MediaRequestErrorCodes.DiscoverOff, "ErrorDiscoverOff")]
    [TestCase(MediaRequestErrorCodes.Restricted, "ErrorRestricted")]
    [TestCase(MediaRequestErrorCodes.DestinationNotAvailable, "ErrorDestinationNotAvailable")]
    [TestCase(MediaRequestErrorCodes.ProfileNotAvailable, "ErrorProfileNotAvailable")]
    [TestCase(MediaRequestErrorCodes.NotPending, "ErrorNotPending")]
    [TestCase("SomethingNew", "ErrorUnknown")]
    [TestCase(null, "ErrorUnknown")]
    public void RefusalMessage_ShouldSayWhy(string? code, string key) =>
        MediaRequestFlow.RefusalMessage(_localizer, code).Should().Be(key);

    [TestCase(MediaRequestErrorCodes.AlreadyInCatalog, "ErrorAlreadyInCatalogSeasons")]
    [TestCase(MediaRequestErrorCodes.AlreadyRequested, "ErrorAlreadyRequestedSeasons")]
    [TestCase(MediaRequestErrorCodes.QuotaExceeded, "ErrorQuotaExceededSeasons")]
    [TestCase(MediaRequestErrorCodes.NotAllowedWholeSerie, "ErrorNotAllowedWholeSerie")]
    public void RefusalMessage_ShouldSpeakOfSeasons_ForARequestOfSeasons(string code, string key) =>
        MediaRequestFlow.RefusalMessage(_localizer, code, seasons: true).Should().Be(key);

    [Test]
    public void RefusalMessage_ShouldSayTheFollowExists_ForAFollowAlreadyThere() =>
        MediaRequestFlow.RefusalMessage(_localizer, MediaRequestErrorCodes.AlreadyRequested, follow: true).Should().Be("FollowExists");

    [Test]
    public void EveryKey_ShouldHaveAFrenchAndAnEnglishSentence()
    {
        var root = Path.GetDirectoryName(ThisFile())!;
        while (!File.Exists(Path.Combine(root, "K7.CI.slnf")))
            root = Path.GetDirectoryName(root)!;
        var resources = Path.Combine(root, "src", "Clients", "Shared", "UI", "Resources", "Components", "Discovery");
        var french = File.ReadAllText(Path.Combine(resources, "MediaRequestFlow.resx"));
        var english = File.ReadAllText(Path.Combine(resources, "MediaRequestFlow.en.resx"));
        string[] codes =
        [
            MediaRequestErrorCodes.AlreadyInCatalog, MediaRequestErrorCodes.AlreadyRequested, MediaRequestErrorCodes.QuotaExceeded,
            MediaRequestErrorCodes.NotAllowed, MediaRequestErrorCodes.NotAllowedWholeSerie, MediaRequestErrorCodes.NotAllowedFollow,
            MediaRequestErrorCodes.NotAllowedProfile, MediaRequestErrorCodes.RequestsOff, MediaRequestErrorCodes.DiscoverOff,
            MediaRequestErrorCodes.Restricted, MediaRequestErrorCodes.DestinationNotAvailable, MediaRequestErrorCodes.ProfileNotAvailable,
            MediaRequestErrorCodes.NotPending, "unknown"
        ];
        var keys = codes.Select(code => MediaRequestFlow.RefusalMessage(_localizer, code))
            .Concat(codes.Select(code => MediaRequestFlow.RefusalMessage(_localizer, code, seasons: true)))
            .Append("FollowExists")
            .Distinct();

        foreach (var key in keys)
        {
            french.Should().Contain($"<data name=\"{key}\"");
            english.Should().Contain($"<data name=\"{key}\"");
        }
    }

    [Test]
    public async Task ReadRefusal_ShouldReadTheCode_FromTheProblemOfTheServer()
    {
        using var response = Answer(
            HttpStatusCode.UnprocessableEntity,
            "{\"type\":\"https://tools.ietf.org/html/rfc4918#section-11.2\",\"title\":\"Unprocessable entity\",\"status\":422,\"detail\":\"QuotaExceeded\"}",
            "application/json");

        var (code, diagnostic) = await K7ServerService.ReadRefusalAsync(response, CancellationToken.None);

        code.Should().Be(MediaRequestErrorCodes.QuotaExceeded);
        diagnostic.Should().BeNull();
    }

    [Test]
    public async Task ReadRefusal_ShouldReadTheCode_WhateverTheCaseOfItsName()
    {
        using var response = Answer(HttpStatusCode.UnprocessableEntity, "{\"Detail\":\"QuotaExceeded\"}", "application/problem+json");

        (await K7ServerService.ReadRefusalAsync(response, CancellationToken.None)).Code.Should().Be(MediaRequestErrorCodes.QuotaExceeded);
    }

    [Test]
    public async Task ReadRefusal_ShouldDescribeTheAnswer_WhenAPageCameInsteadOfTheProblem()
    {
        // What a reverse proxy that replaces error bodies sends back.
        using var response = Answer(HttpStatusCode.UnprocessableEntity, "<html><body>422 Unprocessable</body></html>", "text/html");

        var (code, diagnostic) = await K7ServerService.ReadRefusalAsync(response, CancellationToken.None);

        code.Should().BeNull();
        diagnostic.Should().Contain("status=422").And.Contain("type=text/html").And.Contain("<html><body>422 Unprocessable");
    }

    [Test]
    public async Task ReadRefusal_ShouldDescribeTheAnswer_WhenTheProblemHasNoDetail()
    {
        using var response = Answer(HttpStatusCode.Forbidden, "{\"title\":\"Forbidden\",\"status\":403}", "application/json");

        var (code, diagnostic) = await K7ServerService.ReadRefusalAsync(response, CancellationToken.None);

        code.Should().BeNull();
        diagnostic.Should().Contain("status=403").And.Contain("\"title\":\"Forbidden\"");
    }

    [Test]
    public void LogUnknownRefusal_ShouldWriteWhatTheServerAnswered_WhenTheCodeIsNotKnown()
    {
        var log = Substitute.For<IClientDiagnosticLog>();

        MediaRequestFlow.LogUnknownRefusal(log, "Request", null, "status=422 type=text/html");

        log.Received(1).Write(
            LogLevel.Warning,
            Arg.Any<string>(),
            Arg.Is<string>(message => message.Contains("code=none") && message.Contains("status=422 type=text/html")),
            null);
    }

    [Test]
    public void LogUnknownRefusal_ShouldWriteNothing_WhenTheCodeIsKnown()
    {
        var log = Substitute.For<IClientDiagnosticLog>();

        MediaRequestFlow.LogUnknownRefusal(log, "Request", MediaRequestErrorCodes.QuotaExceeded, null);

        log.DidNotReceiveWithAnyArgs().Write(default, default!, default!, default);
    }

    [Test]
    public void IsKnown_ShouldMatchTheCodesThatHaveTheirOwnSentence()
    {
        string?[] codes =
        [
            MediaRequestErrorCodes.AlreadyInCatalog, MediaRequestErrorCodes.AlreadyRequested, MediaRequestErrorCodes.QuotaExceeded,
            MediaRequestErrorCodes.NotAllowed, MediaRequestErrorCodes.NotAllowedWholeSerie, MediaRequestErrorCodes.NotAllowedFollow,
            MediaRequestErrorCodes.NotAllowedProfile, MediaRequestErrorCodes.RequestsOff, MediaRequestErrorCodes.DiscoverOff,
            MediaRequestErrorCodes.Restricted, MediaRequestErrorCodes.DestinationNotAvailable, MediaRequestErrorCodes.ProfileNotAvailable,
            MediaRequestErrorCodes.NotPending, "SomethingNew", null
        ];

        foreach (var code in codes)
            MediaRequestFlow.IsKnown(code).Should().Be(MediaRequestFlow.RefusalMessage(_localizer, code) != "ErrorUnknown", "code {0}", code);
    }

    private static HttpResponseMessage Answer(HttpStatusCode status, string body, string mediaType) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, mediaType) };

    private static string ThisFile([CallerFilePath] string path = "") => path;
}
