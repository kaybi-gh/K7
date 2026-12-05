using System.Net;
using System.Text;
using K7.Server.Application.Services;
using K7.Server.Domain.Models;
using K7.Server.Infrastructure.MediaProcessing.MetadataProvider;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Infrastructure.MediaProcessing;

[TestFixture]
public class LrcLibLyricsProviderTests
{
    private static readonly LyricsSearchQuery Query = new()
    {
        TrackName = "Wings",
        ArtistName = "Birdy",
        AlbumName = "Fire Within",
        Duration = TimeSpan.FromSeconds(221)
    };

    [Test]
    public async Task FindAsync_ShouldReturnLyrics_WhenExactLookupMatches()
    {
        var handler = new StubHandler(request => request.RequestUri!.AbsolutePath.EndsWith("/get", StringComparison.Ordinal)
            ? Json(HttpStatusCode.OK, """{"trackName":"Wings","artistName":"Birdy","duration":221,"instrumental":false,"plainLyrics":"plain","syncedLyrics":"[00:01.00]synced"}""")
            : Json(HttpStatusCode.OK, "[]"));
        var provider = CreateProvider(handler);

        var lyrics = await provider.FindAsync(Query);

        lyrics.Should().NotBeNull();
        lyrics!.PlainLyrics.Should().Be("plain");
        lyrics.SyncedLyrics.Should().Be("[00:01.00]synced");
        handler.Requests.Should().ContainSingle();
        handler.Requests[0].Query.Should().Contain("track_name=Wings")
            .And.Contain("artist_name=Birdy")
            .And.Contain("album_name=Fire%20Within")
            .And.Contain("duration=221");
    }

    [Test]
    public async Task FindAsync_ShouldFallBackToSearch_WhenExactLookupFindsNothing()
    {
        var handler = new StubHandler(request => request.RequestUri!.AbsolutePath.EndsWith("/get", StringComparison.Ordinal)
            ? Json(HttpStatusCode.NotFound, """{"statusCode":404,"name":"TrackNotFound"}""")
            : Json(HttpStatusCode.OK, """
                [
                  {"trackName":"Wings","artistName":"Birdy","duration":300,"plainLyrics":"live version"},
                  {"trackName":"Wings","artistName":"Someone Else","duration":221,"plainLyrics":"other artist"},
                  {"trackName":"Wings","artistName":"Birdy","duration":222,"plainLyrics":"plain only"},
                  {"trackName":"Wings","artistName":"BIRDY","duration":220,"plainLyrics":"plain","syncedLyrics":"[00:01.00]synced"}
                ]
                """));
        var provider = CreateProvider(handler);

        var lyrics = await provider.FindAsync(Query);

        lyrics.Should().NotBeNull();
        lyrics!.SyncedLyrics.Should().Be("[00:01.00]synced");
        handler.Requests.Should().HaveCount(2);
    }

    [Test]
    public async Task FindAsync_ShouldReturnNull_WhenNoCandidateHasTheSameDuration()
    {
        var handler = new StubHandler(request => request.RequestUri!.AbsolutePath.EndsWith("/get", StringComparison.Ordinal)
            ? Json(HttpStatusCode.NotFound, "{}")
            : Json(HttpStatusCode.OK, """[{"trackName":"Wings","artistName":"Birdy","duration":300,"plainLyrics":"live version"}]"""));
        var provider = CreateProvider(handler);

        var lyrics = await provider.FindAsync(Query);

        lyrics.Should().BeNull();
    }

    [Test]
    public async Task FindAsync_ShouldReportInstrumental_WhenRecordHasNoLyrics()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK, """{"trackName":"Wings","artistName":"Birdy","duration":221,"instrumental":true,"plainLyrics":null,"syncedLyrics":null}"""));
        var provider = CreateProvider(handler);

        var lyrics = await provider.FindAsync(Query);

        lyrics.Should().NotBeNull();
        lyrics!.Instrumental.Should().BeTrue();
        lyrics.PlainLyrics.Should().BeNull();
        lyrics.SyncedLyrics.Should().BeNull();
    }

    [Test]
    public async Task FindAsync_ShouldThrow_WhenProviderFails()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.InternalServerError, "{}"));
        var provider = CreateProvider(handler);

        var act = () => provider.FindAsync(Query);

        await act.Should().ThrowAsync<HttpRequestException>();
    }

    private static LrcLibLyricsProvider CreateProvider(StubHandler handler) =>
        new(new HttpClient(handler), new OutboundRateLimiter(), NullLogger<LrcLibLyricsProvider>.Instance);

    private static HttpResponseMessage Json(HttpStatusCode statusCode, string body) =>
        new(statusCode) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(respond(request));
        }
    }
}
