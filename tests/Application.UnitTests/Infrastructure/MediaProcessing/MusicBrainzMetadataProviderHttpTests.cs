using System.Net;
using System.Text;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Services;
using K7.Server.Infrastructure.MediaProcessing.MetadataProvider;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Infrastructure.MediaProcessing;

[TestFixture]
public class MusicBrainzMetadataProviderHttpTests
{
    private const string GroupId = "48117b90-a16e-34ca-a514-19c702df1158";
    private const string ReleaseId = "51467269-3122-3d7e-92b2-0f0a694d30c1";

    private const string ReleaseJson = """
        {
          "id": "51467269-3122-3d7e-92b2-0f0a694d30c1",
          "title": "Discovery",
          "media": [
            { "position": 1, "track-count": 2, "tracks": [
              { "position": 1, "title": "One More Time", "length": 320000 },
              { "position": 2, "title": "Aerodynamic", "length": 207000 } ] }
          ]
        }
        """;

    private BoundedMemoryCache _cache = null!;
    private RecordingHandler _handler = null!;
    private HttpClient _httpClient = null!;
    private MusicBrainzMetadataProvider _provider = null!;

    [SetUp]
    public void SetUp()
    {
        _cache = new BoundedMemoryCache();
        _handler = new RecordingHandler();
        _httpClient = new HttpClient(_handler);
        _provider = new MusicBrainzMetadataProvider(
            _httpClient,
            new OutboundRateLimiter(),
            _cache,
            new LidarrMetadataMirror(new HttpClient(_handler, disposeHandler: false), new LidarrMirrorHealth(TimeProvider.System)),
            NullLogger<MusicBrainzMetadataProvider>.Instance);

        _handler.Answer($"/ws/2/release/{ReleaseId}", ReleaseJson);
        _handler.Answer($"/ws/2/release-group/{GroupId}", $$"""{"id":"{{GroupId}}","title":"Discovery","first-release-date":"2001-03-12"}""");
        _handler.Answer("/ws/2/release", $$"""{"releases":[{"id":"{{ReleaseId}}","media":[{"track-count":2}]}]}""");
    }

    [TearDown]
    public void TearDown()
    {
        _httpClient.Dispose();
        _handler.Dispose();
        _cache.Dispose();
    }

    [Test]
    public async Task FetchMetadata_ShouldNotReadAgainTheEditionTheIdentificationJustRead()
    {
        var candidateTracks = await _provider.GetCandidateTracksAsync(ReleaseId);

        var metadata = await _provider.FetchMetadata(GroupId, "en");

        candidateTracks.Select(t => t.Title).Should().Equal("One More Time", "Aerodynamic");
        metadata.Tracks.Select(t => t.Title).Should().Equal("One More Time", "Aerodynamic");
        _handler.Paths.Count(p => p == $"/ws/2/release/{ReleaseId}").Should().Be(1);
    }

    [Test]
    public async Task GetCandidateTracks_ShouldAskAgain_WhenTheEditionCouldNotBeRead()
    {
        _handler.Fail($"/ws/2/release/{ReleaseId}");
        (await _provider.GetCandidateTracksAsync(ReleaseId)).Should().BeEmpty();

        _handler.Answer($"/ws/2/release/{ReleaseId}", ReleaseJson);

        (await _provider.GetCandidateTracksAsync(ReleaseId)).Should().HaveCount(2, "a failure is not kept as an answer");
    }

    [Test]
    public async Task FetchMetadata_ShouldKeepTheAddressTheArchiveSendsTo_WithoutDownloadingThePicture()
    {
        _handler.AnswerPicture($"/release-group/{GroupId}/front-500");

        var metadata = await _provider.FetchMetadata(GroupId, "en");

        metadata.Pictures.Single().OriginalRemoteUri!.ToString().Should().Be($"https://coverartarchive.org/release-group/{GroupId}/front-500");
        _handler.PictureRead.Should().BeFalse("the address is in the headers of the answer");
    }

    [Test]
    public async Task FetchBackdropUrl_ShouldReadTheWidePictureOfTheArtist_AtTheServerLidarrAsks()
    {
        const string artistId = "056e4f3e-d505-4dad-8ec1-d04f521cbb56";
        _handler.Answer($"/ws/2/artist/{artistId}", $$"""{"id":"{{artistId}}","name":"Daft Punk","sort-name":"Daft Punk","type":"Group"}""");
        _handler.Answer(
            $"/api/v0.4/artist/{artistId}",
            $$"""{"id":"{{artistId}}","artistname":"Daft Punk","images":[{"CoverType":"Poster","remoteUrl":"http://assets.fanart.tv/poster.jpg"},{"CoverType":"Fanart","remoteUrl":"http://assets.fanart.tv/fanart.jpg"}]}""");

        var details = await _provider.FetchByProviderIdAsync(artistId, "en");
        var asked = _handler.Paths.Count(path => path.StartsWith("/api/v0.4/", StringComparison.Ordinal));
        var backdrop = await _provider.FetchBackdropUrlAsync(artistId);

        details!.Name.Should().Be("Daft Punk");
        asked.Should().Be(0, "the details of an artist do not ask for its wide picture: a scan reads every artist");
        backdrop.Should().Be("https://assets.fanart.tv/fanart.jpg");
    }

    [Test]
    public async Task FetchByProviderId_ShouldStillAnswer_WhenTheServerLidarrAsksDoesNotKnowTheArtist()
    {
        const string artistId = "aaaaaaaa-d505-4dad-8ec1-d04f521cbb56";
        _handler.Answer($"/ws/2/artist/{artistId}", $$"""{"id":"{{artistId}}","name":"Unknown Band","sort-name":"Unknown Band","type":"Group"}""");

        var details = await _provider.FetchByProviderIdAsync(artistId, "en");

        details!.Name.Should().Be("Unknown Band");
        (await _provider.FetchBackdropUrlAsync(artistId)).Should().BeNull();
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, string?> _answers = [];
        private readonly HashSet<string> _pictures = [];

        public List<string> Paths { get; } = [];

        public bool PictureRead { get; private set; }

        public void Answer(string path, string json) => _answers[path] = json;

        public void Fail(string path) => _answers[path] = null;

        public void AnswerPicture(string path) => _pictures.Add(path);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            lock (_answers)
                Paths.Add(path);

            if (_pictures.Contains(path))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    RequestMessage = request,
                    Content = new StreamContent(new TellingStream(() => PictureRead = true))
                });
            }

            if (!_answers.TryGetValue(path, out var json))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request });

            return Task.FromResult(json is null
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { RequestMessage = request }
                : new HttpResponseMessage(HttpStatusCode.OK)
                {
                    RequestMessage = request,
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                });
        }
    }

    // A picture that says when somebody reads it.
    private sealed class TellingStream(Action read) : MemoryStream(new byte[64 * 1024])
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            read();
            return base.Read(buffer, offset, count);
        }

        public override int Read(Span<byte> buffer)
        {
            read();
            return base.Read(buffer);
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            read();
            return base.ReadAsync(buffer, cancellationToken);
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            read();
            return base.ReadAsync(buffer, offset, count, cancellationToken);
        }
    }
}
