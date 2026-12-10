using System.Net;
using System.Text;
using K7.Server.Application.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.MediaProcessing.MetadataProvider;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Infrastructure.MediaProcessing;

/// <summary>The copy of MusicBrainz as it is called, and MusicBrainz behind it when the copy is away.</summary>
[TestFixture]
public class LidarrMetadataMirrorHttpTests
{
    private const string ArtistId = "056e4f3e-d505-4dad-8ec1-d04f521cbb56";
    private const string ArtistPath = "/api/v0.4/artist/" + ArtistId;

    private const string ArtistJson = """
        {
          "id": "056e4f3e-d505-4dad-8ec1-d04f521cbb56",
          "artistname": "AC/DC",
          "overview": "A band.",
          "images": [
            { "CoverType": "Poster", "Url": "https://assets.fanart.tv/poster.jpg", "remoteUrl": "http://assets.fanart.tv/poster.jpg" },
            { "CoverType": "Fanart", "remoteUrl": "https://internal.example/fanart.jpg" }
          ],
          "Albums": [
            { "Id": "a1", "Title": "Back in Black", "Type": "Album", "SecondaryTypes": [], "ReleaseStatuses": ["Official"], "ReleaseDate": "1980-07-25" }
          ]
        }
        """;

    private TestTimeProvider _time = null!;
    private RoutingHandler _handler = null!;
    private HttpClient _mirrorClient = null!;
    private HttpClient _providerClient = null!;
    private LidarrMirrorHealth _health = null!;
    private LidarrMetadataMirror _mirror = null!;

    [SetUp]
    public void SetUp()
    {
        _time = new TestTimeProvider(new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero));
        _handler = new RoutingHandler();
        _mirrorClient = new HttpClient(_handler, disposeHandler: false);
        _providerClient = new HttpClient(_handler, disposeHandler: false);
        _health = new LidarrMirrorHealth(_time);
        _mirror = new LidarrMetadataMirror(_mirrorClient, _health);
    }

    [TearDown]
    public void TearDown()
    {
        _mirrorClient.Dispose();
        _providerClient.Dispose();
        _handler.Dispose();
    }

    private MusicBrainzExternalCatalogProvider Provider() =>
        new(_providerClient, _mirror, new OutboundRateLimiter(), NullLogger<MusicBrainzExternalCatalogProvider>.Instance);

    [Test]
    public async Task Artist_ShouldBeAskedOnce_ForItsTextItsReleasesAndItsPicture()
    {
        _handler.Answer(ArtistPath, ArtistJson);

        var artist = await _mirror.GetArtistAsync(ArtistId, CancellationToken.None);
        var releases = await _mirror.GetArtistReleasesAsync(ArtistId, 250, CancellationToken.None);
        var pictures = await _mirror.GetArtistPicturesAsync([ArtistId], CancellationToken.None);

        artist!.Title.Title.Should().Be("AC/DC");
        releases.Should().ContainSingle().Which.Title.Should().Be("Back in Black");
        pictures[ArtistId].Should().Be("https://assets.fanart.tv/poster.jpg");
        _handler.Count(ArtistPath).Should().Be(1);
    }

    [Test]
    public async Task Artist_ShouldBeAskedAgain_OnceWhatWasReadIsOld()
    {
        _handler.Answer(ArtistPath, ArtistJson);
        await _mirror.GetArtistAsync(ArtistId, CancellationToken.None);

        _time.Advance(TimeSpan.FromMinutes(11));
        await _mirror.GetArtistAsync(ArtistId, CancellationToken.None);

        _handler.Count(ArtistPath).Should().Be(2);
    }

    [Test]
    public async Task Picture_ShouldBeLeftOut_WhenItIsNotServedByAHostThePicturesComeFrom()
    {
        _handler.Answer(ArtistPath, ArtistJson);

        (await _mirror.GetArtistBackdropAsync(ArtistId, CancellationToken.None)).Should().BeNull();
        LidarrMetadataMirror.IsKnownImageHost("https://assets.fanart.tv/a.jpg").Should().BeTrue();
        LidarrMetadataMirror.IsKnownImageHost("https://r2.theaudiodb.com/a.jpg").Should().BeTrue();
        LidarrMetadataMirror.IsKnownImageHost("https://evilfanart.tv/a.jpg").Should().BeFalse();
        LidarrMetadataMirror.IsKnownImageHost("https://169.254.169.254/latest").Should().BeFalse();
    }

    [Test]
    public async Task Mirror_ShouldStillBeAsked_AfterOneFailure_AndBeLeftAloneAfterSeveralInARow()
    {
        _handler.Answer(ArtistPath, HttpStatusCode.InternalServerError);
        var read = () => _mirror.GetArtistAsync(ArtistId, CancellationToken.None);

        await read.Should().ThrowAsync<HttpRequestException>();
        _mirror.IsAvailable.Should().BeTrue("one slow or failed answer is not an outage");

        for (var i = 1; i < LidarrMirrorHealth.FailuresBeforeRest; i++)
            await read.Should().ThrowAsync<HttpRequestException>();

        _mirror.IsAvailable.Should().BeFalse();
        _time.Advance(TimeSpan.FromMinutes(6));
        _mirror.IsAvailable.Should().BeTrue();
    }

    [Test]
    public async Task Mirror_ShouldCountFailuresInARowOnly()
    {
        _handler.Answer(ArtistPath, HttpStatusCode.InternalServerError);
        _handler.Answer("/api/v0.4/album/known", """{"id":"known","title":"Known","releasestatuses":["Official"]}""");
        var fail = () => _mirror.GetArtistAsync(ArtistId, CancellationToken.None);

        for (var i = 0; i < LidarrMirrorHealth.FailuresBeforeRest + 2; i++)
        {
            await fail.Should().ThrowAsync<HttpRequestException>();
            await _mirror.GetAlbumAsync("known", 250, CancellationToken.None);
        }

        _mirror.IsAvailable.Should().BeTrue("an answer between two failures says the server is there");
    }

    [Test]
    public async Task Mirror_ShouldBeLeftAloneAtOnce_ForTheTimeItAsksFor()
    {
        _handler.Answer(ArtistPath, HttpStatusCode.TooManyRequests, retryAfter: TimeSpan.FromSeconds(90));

        var read = () => _mirror.GetArtistAsync(ArtistId, CancellationToken.None);

        await read.Should().ThrowAsync<HttpRequestException>();
        _mirror.IsAvailable.Should().BeFalse();
        _time.Advance(TimeSpan.FromSeconds(91));
        _mirror.IsAvailable.Should().BeTrue();
    }

    [Test]
    public async Task Mirror_ShouldGiveUp_WhenTheBodyOfAnAnswerNeverComes()
    {
        _mirrorClient.Timeout = TimeSpan.FromMilliseconds(200);
        _handler.Stall(ArtistPath);

        var read = () => _mirror.GetArtistAsync(ArtistId, CancellationToken.None);

        await read.Should().ThrowAsync<HttpRequestException>("the time limit covers the body, not the headers only");
    }

    [Test]
    public async Task Search_ShouldBringTheAlbumsOfTheArtistNamed_HoweverItsNameWasPunctuated()
    {
        _handler.Answer("/api/v0.4/search", uri => uri.Query.Contains("type=artist", StringComparison.Ordinal) ? $"[{ArtistJson}]" : "[]");

        var found = await Provider().SearchAsync("ac dc");

        found.Select(t => t.MediaType).Should().Equal(MediaType.MusicArtist, MediaType.MusicAlbum);
        found[1].Title.Should().Be("Back in Black");
        _handler.Hosts.Should().NotContain("musicbrainz.org");
    }

    [Test]
    public async Task Search_ShouldAskMusicBrainz_WhenTheCopyFails()
    {
        _handler.Answer("/api/v0.4/search", HttpStatusCode.BadGateway);
        _handler.Answer("/ws/2/artist", $$"""{"artists":[{"id":"{{ArtistId}}","name":"AC/DC","score":100}]}""");
        _handler.Answer("/ws/2/release-group", """{"release-groups":[]}""");
        _handler.Answer(ArtistPath, HttpStatusCode.BadGateway);
        _handler.Answer("/sparql", """{"results":{"bindings":[]}}""");

        var found = await Provider().SearchAsync("AC/DC");

        found.Should().ContainSingle().Which.Title.Should().Be("AC/DC");
        _handler.Hosts.Should().Contain("musicbrainz.org");
    }

    [Test]
    public async Task Album_ShouldBeReadAtMusicBrainz_WhenTheCopyDoesNotKnowIt()
    {
        const string albumId = "48117b90-a16e-34ca-a514-19c702df1158";
        _handler.Answer($"/api/v0.4/album/{albumId}", HttpStatusCode.NotFound);
        _handler.Answer($"/ws/2/release-group/{albumId}", $$"""{"id":"{{albumId}}","title":"Discovery","first-release-date":"2001-03-12","primary-type":"Album"}""");
        // The editions are listed first, then the one the album stands for is read.
        _handler.Answer(
            "/ws/2/release",
            """{"releases":[{"id":"deluxe","status":"Official","date":"2009-01-05","media":[{"track-count":20}]},{"id":"original","status":"Official","date":"2001-03-12","media":[{"track-count":1}]}]}""");
        _handler.Answer("/ws/2/release/original", """{"id":"original","media":[{"tracks":[{"title":"One More Time","length":320000}]}]}""");

        var album = await Provider().GetDetailsAsync(MediaType.MusicAlbum, albumId);

        album!.Title.Title.Should().Be("Discovery");
        album.Tracks.Should().ContainSingle().Which.Title.Should().Be("One More Time");
        album.EditionExternalId.Should().Be("original");
        _mirror.IsAvailable.Should().BeTrue("not knowing an album is an answer");
    }

    private sealed class RoutingHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, Func<Uri, HttpResponseMessage>> _answers = [];
        private readonly List<Uri> _requests = [];
        private readonly Lock _gate = new();

        public IReadOnlyList<string> Hosts
        {
            get
            {
                lock (_gate)
                    return [.. _requests.Select(r => r.Host).Distinct()];
            }
        }

        public int Count(string path)
        {
            lock (_gate)
                return _requests.Count(r => r.AbsolutePath == path);
        }

        public void Answer(string path, string json) => Answer(path, _ => json);

        public void Answer(string path, Func<Uri, string> json) =>
            _answers[path] = uri => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json(uri), Encoding.UTF8, "application/json")
            };

        public void Answer(string path, HttpStatusCode status, TimeSpan? retryAfter = null) =>
            _answers[path] = _ =>
            {
                var response = new HttpResponseMessage(status);
                if (retryAfter is { } delay)
                    response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(delay);
                return response;
            };

        /// <summary>The headers come at once and the body never does.</summary>
        public void Stall(string path) =>
            _answers[path] = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new StalledStream()) };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            lock (_gate)
                _requests.Add(uri);

            return Task.FromResult(_answers.TryGetValue(uri.AbsolutePath, out var answer)
                ? answer(uri)
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    private sealed class StalledStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
