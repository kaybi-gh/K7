using System.Net;
using System.Text;
using System.Web;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.MediaProcessing.MetadataProvider;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Infrastructure.MediaProcessing;

/// <summary>The artists MusicBrainz names in another writing get the English name Wikidata has.</summary>
[TestFixture]
public class MusicBrainzReadableNamesTests
{
    private const string AdoId = "e134b52f-2e9e-4734-9bc3-bea9648d1fa1";
    private const string OtherId = "9ddd7abc-9e1b-471d-8031-583bc6bc8be9";
    private const string Kana = "アド";
    private const string Cyrillic = "Чайковский";

    private const string NamesJson = """
        {
          "results": {
            "bindings": [
              { "mbid": { "value": "e134b52f-2e9e-4734-9bc3-bea9648d1fa1" }, "name": { "value": "Ado" } },
              { "mbid": { "value": "9ddd7abc-9e1b-471d-8031-583bc6bc8be9" }, "name": { "value": "Чай" } }
            ]
          }
        }
        """;

    private AnsweringHandler _handler = null!;
    private HttpClient _client = null!;
    private HttpClient _mirrorClient = null!;

    [SetUp]
    public void SetUp()
    {
        _handler = new AnsweringHandler();
        _client = new HttpClient(_handler, disposeHandler: false);
        _mirrorClient = new HttpClient(_handler, disposeHandler: false);
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
        _mirrorClient.Dispose();
        _handler.Dispose();
    }

    private MusicBrainzExternalCatalogProvider Provider() =>
        new(
            _client,
            new LidarrMetadataMirror(_mirrorClient, new LidarrMirrorHealth(new TestTimeProvider(DateTimeOffset.UtcNow))),
            new OutboundRateLimiter(),
            NullLogger<MusicBrainzExternalCatalogProvider>.Instance);

    private static ExternalTitle Artist(string id, string name) =>
        new(MediaType.MusicArtist, id, name, null, null, null, null, null);

    private static ExternalTitle Album(string title, string? artistName, string? artistId) =>
        new(MediaType.MusicAlbum, Guid.NewGuid().ToString(), title, null, null, null, null, null, Subtitle: artistName, ParentExternalId: artistId);

    [Test]
    public async Task WithReadableNamesAsync_ShouldAskNothing_WhenEveryNameIsRead()
    {
        var titles = new[] { Artist(AdoId, "Ado"), Album("Kyougen", "Ado", AdoId), Album(Kana, "Ado", AdoId) };

        var named = await Provider().WithReadableNamesAsync(titles, CancellationToken.None);

        named.Should().Equal(titles);
        _handler.Requests.Should().BeEmpty();
    }

    [Test]
    public async Task WithReadableNamesAsync_ShouldNameTheArtistInEnglish_WhenItsNameIsInAnotherWriting()
    {
        _handler.Answer(HttpStatusCode.OK, NamesJson);

        var named = await Provider().WithReadableNamesAsync([Artist(AdoId, Kana), Artist("not-an-id", Kana)], CancellationToken.None);

        named[0].Title.Should().Be("Ado");
        named[1].Title.Should().Be(Kana, "only an identifier of MusicBrainz is asked");
        var asked = _handler.Requests.Should().ContainSingle("the artists are asked together").Which;
        asked.Host.Should().Be("query.wikidata.org");
        var sparql = HttpUtility.ParseQueryString(asked.Query)["query"];
        sparql.Should().Contain($"\"{AdoId}\"").And.Contain("LANG(?name) = \"en\"").And.NotContain("not-an-id");
    }

    [Test]
    public async Task WithReadableNamesAsync_ShouldNameTheArtistOfAnAlbum_AndKeepItsTitle()
    {
        _handler.Answer(HttpStatusCode.OK, NamesJson);

        var named = await Provider().WithReadableNamesAsync([Album(Kana, Kana, AdoId), Album("Live", Kana, null)], CancellationToken.None);

        named[0].Subtitle.Should().Be("Ado");
        named[0].Title.Should().Be(Kana, "an album has no title in another writing");
        named[1].Subtitle.Should().Be(Kana, "an album without a known artist has nobody to ask about");
    }

    [Test]
    public async Task WithReadableNamesAsync_ShouldKeepTheName_WhenTheOneFoundIsNotReadEither()
    {
        _handler.Answer(HttpStatusCode.OK, NamesJson);

        var named = await Provider().WithReadableNamesAsync([Artist(OtherId, Cyrillic)], CancellationToken.None);

        named[0].Title.Should().Be(Cyrillic);
    }

    [Test]
    public async Task WithReadableNamesAsync_ShouldKeepTheNames_WhenWikidataFails()
    {
        _handler.Answer(HttpStatusCode.InternalServerError, "");

        var named = await Provider().WithReadableNamesAsync([Artist(AdoId, Kana)], CancellationToken.None);

        named[0].Title.Should().Be(Kana);
    }

    [Test]
    public async Task GetTrendingArtistsAsync_ShouldNameInEnglishTheArtistsOfTheList()
    {
        _handler.Answer(HttpStatusCode.OK, NamesJson);
        _handler.AnswerHost(
            "api.listenbrainz.org",
            """{"payload":{"artists":[{"artist_mbid":"e134b52f-2e9e-4734-9bc3-bea9648d1fa1","artist_name":"アド"}]}}""");

        var artists = await Provider().GetTrendingArtistsAsync();

        artists.Should().ContainSingle().Which.Title.Should().Be("Ado");
    }

    private sealed class AnsweringHandler : HttpMessageHandler
    {
        private readonly List<Uri> _requests = [];
        private readonly Dictionary<string, string> _byHost = [];
        private readonly Lock _gate = new();
        private HttpStatusCode _status = HttpStatusCode.NotFound;
        private string _body = "";

        public IReadOnlyList<Uri> Requests
        {
            get
            {
                lock (_gate)
                    return [.. _requests];
            }
        }

        public void Answer(HttpStatusCode status, string body)
        {
            _status = status;
            _body = body;
        }

        public void AnswerHost(string host, string body) => _byHost[host] = body;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (_gate)
                _requests.Add(request.RequestUri!);

            return Task.FromResult(_byHost.TryGetValue(request.RequestUri!.Host, out var body)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(_status) { Content = new StringContent(_body, Encoding.UTF8, "application/json") });
        }
    }
}
