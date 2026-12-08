using System.Net;
using System.Text;
using System.Web;
using K7.Server.Application.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.MediaProcessing.MetadataProvider;
using K7.Shared.Dtos.Discovery;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Infrastructure.MediaProcessing;

/// <summary>The albums of the Browse view as they are asked to MusicBrainz, one search per page.</summary>
[TestFixture]
public class MusicBrainzExternalCatalogProviderBrowseTests
{
    private const string Excluded = "AND NOT secondarytype:(compilation OR live OR remix OR \"dj-mix\" OR demo OR interview OR spokenword OR audiobook)";

    private const string PageJson = """
        {
          "count": 150,
          "offset": 0,
          "release-groups": [
            {
              "id": "48117b90-a16e-34ca-a514-19c702df1158",
              "title": "Discovery",
              "primary-type": "Album",
              "first-release-date": "2001-03-12",
              "artist-credit": [ { "name": "Daft Punk", "artist": { "id": "056e4f3e-d505-4dad-8ec1-d04f521cbb56" } } ]
            },
            { "id": "no-title" },
            {
              "id": "c8f2f6c6-0e1f-4f2b-9b83-1f6b1c3b9a10",
              "title": "Da Funk",
              "primary-type": "Single",
              "first-release-date": "1995",
              "artist-credit": [ { "name": "Daft Punk", "artist": { "id": "056e4f3e-d505-4dad-8ec1-d04f521cbb56" } } ]
            }
          ]
        }
        """;

    private CapturingHandler _handler = null!;
    private HttpClient _client = null!;
    private HttpClient _mirrorClient = null!;

    [SetUp]
    public void SetUp()
    {
        _handler = new CapturingHandler();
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

    private static ExternalBrowseRequest Albums(int page = 1) => new() { MediaType = MediaType.MusicAlbum, Page = page };

    [Test]
    public void BrowseQuery_ShouldNarrowToTheKindTheGenreAndTheDecade()
    {
        var query = MusicBrainzExternalCatalogProvider.BrowseQuery(
            Albums() with { ReleaseKind = MusicReleaseKinds.Ep, GenreId = "hip hop", Decade = 1990 });

        query.Should().Be($"primarytype:(ep) AND tag:\"hip hop\" AND firstreleasedate:[1990 TO 1999-12-31] {Excluded}");
    }

    [Test]
    public void BrowseQuery_ShouldTakeTheThreeKindsARequestCanTake_WhenNothingIsChosen()
    {
        MusicBrainzExternalCatalogProvider.BrowseQuery(Albums())
            .Should().Be($"primarytype:(album OR ep OR single) {Excluded}");
    }

    [Test]
    public void BrowseQuery_ShouldNotLetAQuoteEndTheGenreEarly()
    {
        MusicBrainzExternalCatalogProvider.BrowseQuery(Albums() with { GenreId = "rock\" OR tag:pop" })
            .Should().Contain("tag:\"rock OR tag:pop\"");
    }

    [Test]
    public async Task Browse_ShouldAskMusicBrainzOnce_ForThePageAskedFor()
    {
        _handler.Answer(HttpStatusCode.OK, """{"count":0,"release-groups":[]}""");

        await Provider().BrowseAlbumsAsync(Albums(page: 3) with { GenreId = "rock", Decade = 1970 });

        var asked = _handler.Requests.Should().ContainSingle().Which;
        asked.Host.Should().Be("musicbrainz.org", "the copy of MusicBrainz has no search by genre");
        asked.AbsolutePath.Should().Be("/ws/2/release-group");
        var values = HttpUtility.ParseQueryString(asked.Query);
        values["limit"].Should().Be("100");
        values["offset"].Should().Be("200");
        values["fmt"].Should().Be("json");
        values["query"].Should().Be(
            $"primarytype:(album OR ep OR single) AND tag:\"rock\" AND firstreleasedate:[1970 TO 1979-12-31] {Excluded}");
    }

    [Test]
    public async Task Browse_ShouldReadTheAlbumsOfThePage_AndSayMoreFollow()
    {
        _handler.Answer(HttpStatusCode.OK, PageJson);

        var page = await Provider().BrowseAlbumsAsync(Albums());

        page.HasMore.Should().BeTrue();
        page.Titles.Select(t => t.Title).Should().Equal("Discovery", "Da Funk");
        var album = page.Titles[0];
        album.MediaType.Should().Be(MediaType.MusicAlbum);
        album.Subtitle.Should().Be("Daft Punk");
        album.ParentExternalId.Should().Be("056e4f3e-d505-4dad-8ec1-d04f521cbb56");
        album.ReleaseKind.Should().Be(MusicReleaseKinds.Album);
        album.ReleaseDate.Should().Be(new DateOnly(2001, 3, 12));
        album.PosterUrl.Should().StartWith("https://coverartarchive.org/release-group/48117b90-a16e-34ca-a514-19c702df1158/front-");
        page.Titles[1].ReleaseKind.Should().Be(MusicReleaseKinds.Single);
        page.Titles[1].ReleaseYear.Should().Be(1995);
        _handler.Requests.Should().ContainSingle("a page costs one call, nothing is asked per album");
    }

    [Test]
    public async Task Browse_ShouldSayNoMoreFollow_OnTheLastPage()
    {
        _handler.Answer(HttpStatusCode.OK, PageJson.Replace("\"count\": 150", "\"count\": 103", StringComparison.Ordinal));

        var page = await Provider().BrowseAlbumsAsync(Albums(page: 2));

        page.HasMore.Should().BeFalse();
    }

    [Test]
    public async Task Browse_ShouldAnswerAnEmptyPage_WhenMusicBrainzRefusesTheSearch()
    {
        _handler.Answer(HttpStatusCode.BadRequest, "{}");

        var page = await Provider().BrowseAlbumsAsync(Albums());

        page.Titles.Should().BeEmpty();
        page.HasMore.Should().BeFalse();
    }

    [Test]
    public async Task Browse_ShouldThrow_WhenMusicBrainzFails()
    {
        _handler.Answer(HttpStatusCode.InternalServerError, "");

        var read = () => Provider().BrowseAlbumsAsync(Albums());

        // The service that keeps the pages tells a failure from an empty page.
        await read.Should().ThrowAsync<HttpRequestException>();
    }

    private sealed class CapturingHandler : HttpMessageHandler
    {
        private readonly List<Uri> _requests = [];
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

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (_gate)
                _requests.Add(request.RequestUri!);

            return Task.FromResult(new HttpResponseMessage(_status) { Content = new StringContent(_body, Encoding.UTF8, "application/json") });
        }
    }
}
