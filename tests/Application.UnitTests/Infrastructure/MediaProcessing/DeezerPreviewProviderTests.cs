using System.Net;
using System.Text;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Services;
using K7.Server.Infrastructure.MediaProcessing.MetadataProvider;

namespace K7.Server.Application.UnitTests.Infrastructure.MediaProcessing;

[TestFixture]
public class DeezerPreviewProviderTests
{
    private const string Preview = "https://cdnt-preview.dzcdn.net/api/1/1/f/8/c/0/one.mp3?hdnea=exp=1~hmac=abc";

    private const string TracksJson = """
        {
          "data": [
            { "title": "One More Time", "track_position": 1, "disk_number": 1, "preview": "https://cdnt-preview.dzcdn.net/api/1/1/f/8/c/0/one.mp3?hdnea=exp=1~hmac=abc" },
            { "title": "Aerodynamic", "track_position": 2, "disk_number": 1, "preview": "" },
            { "title": "Digital Love", "track_position": 3, "disk_number": 1, "preview": "https://evil.example.com/three.mp3" },
            { "title": "Bonus", "track_position": 1, "disk_number": 2, "preview": "https://cdns-preview-b.dzcdn.net/bonus.mp3" }
          ],
          "total": 4
        }
        """;

    private BoundedMemoryCache _cache = null!;
    private RecordingHandler _handler = null!;
    private HttpClient _httpClient = null!;
    private DeezerPreviewProvider _provider = null!;

    [SetUp]
    public void SetUp()
    {
        _cache = new BoundedMemoryCache();
        _handler = new RecordingHandler();
        _httpClient = new HttpClient(_handler);
        _provider = new DeezerPreviewProvider(_httpClient, _cache);
    }

    [TearDown]
    public void TearDown()
    {
        _httpClient.Dispose();
        _handler.Dispose();
        _cache.Dispose();
    }

    private static DeezerPreviewProvider.DeezerAlbum Album(long id, string title, string artist, int tracks) =>
        new(id, title, tracks, new DeezerPreviewProvider.DeezerArtist(artist));

    private static string SearchJson(params (long Id, string Title, string Artist, int Tracks)[] albums) =>
        "{\"data\":[" + string.Join(',', albums.Select(a =>
            $$"""{"id":{{a.Id}},"title":"{{a.Title}}","nb_tracks":{{a.Tracks}},"artist":{"name":"{{a.Artist}}"} }""")) + "]}";

    [Test]
    public void ChooseAlbum_ShouldKeepTheAlbumOfThatName_NotTheFirstOneOfTheArtist()
    {
        var albums = new[]
        {
            Album(1, "The Dark Side of the Moon", "Pink Floyd", 10),
            Album(2, "The Wall", "Pink Floyd", 26),
            Album(3, "The Wall", "Somebody Else", 26)
        };

        DeezerPreviewProvider.ChooseAlbum(albums, "Pink Floyd", "The Wall", 26).Should().Be(2);
    }

    [Test]
    public void ChooseAlbum_ShouldTakeTheEditionWithTheClosestNumberOfTracks_WhenNoneHasTheExactTitle()
    {
        var albums = new[]
        {
            Album(1, "Abbey Road (Super Deluxe Edition)", "The Beatles", 40),
            Album(2, "Abbey Road (Remastered 2009)", "The Beatles", 17)
        };

        DeezerPreviewProvider.ChooseAlbum(albums, "The Beatles", "Abbey Road", 17).Should().Be(2);
    }

    [Test]
    public void ChooseAlbum_ShouldPreferTheExactTitle_AndReadNamesWithoutAccentsOrCase()
    {
        var albums = new[]
        {
            Album(1, "Lemonade (Deluxe)", "BEYONCE", 13),
            Album(2, "Lemonade", "Beyonce", 12)
        };

        DeezerPreviewProvider.ChooseAlbum(albums, "Beyoncé", "Lemonade", 13).Should().Be(2);
    }

    [Test]
    public void ChooseAlbum_ShouldKeepNothing_WhenNoAlbumMatches()
    {
        DeezerPreviewProvider.ChooseAlbum([Album(1, "Homework", "Daft Punk", 16)], "Daft Punk", "Discovery", 14).Should().Be(0);
        DeezerPreviewProvider.ChooseAlbum([Album(1, "Discovery", "Daft Punk", 14)], "Daft Punk", "( )", 14).Should().Be(0);
    }

    [Test]
    public async Task GetAlbumTracks_ShouldGiveTheTracksThatCanBeHeard_FromTheNetworkOfDeezerOnly()
    {
        _handler.Answer("/search/album", SearchJson((302127, "Discovery", "Daft Punk", 14)));
        _handler.Answer("/album/302127/tracks", TracksJson);

        var tracks = await _provider.GetAlbumTracksAsync("Daft Punk", "Discovery", 14);

        tracks.Select(t => (t.Disc, t.Position, t.Title)).Should().Equal((1, 1, "One More Time"), (2, 1, "Bonus"));
        tracks[0].Url.Should().Be(Preview);
        _handler.Requests.Should().HaveCount(2);
        Uri.UnescapeDataString(_handler.Requests[0].Query).Should().Contain("artist:\"Daft Punk\" album:\"Discovery\"");
    }

    [Test]
    public async Task GetAlbumTracks_ShouldSearchInPlainWords_WhenTheSearchByFieldFindsNothing()
    {
        _handler.Answer("/search/album", request =>
            Uri.UnescapeDataString(request.Query).Contains("artist:", StringComparison.Ordinal)
                ? "{\"data\":[],\"total\":0}"
                : SearchJson((94528282, "Lemonade", "Beyonce", 13)));
        _handler.Answer("/album/94528282/tracks", TracksJson);

        var tracks = await _provider.GetAlbumTracksAsync("Beyoncé", "Lemonade", 13);

        tracks.Should().HaveCount(2);
        _handler.Requests.Should().HaveCount(3);
    }

    [Test]
    public async Task GetAlbumTracks_ShouldRememberTheAlbum_AndReadItsTracksAgain()
    {
        _handler.Answer("/search/album", SearchJson((302127, "Discovery", "Daft Punk", 14)));
        _handler.Answer("/album/302127/tracks", TracksJson);

        await _provider.GetAlbumTracksAsync("Daft Punk", "Discovery", 14);
        await _provider.GetAlbumTracksAsync("Daft Punk", "Discovery", 14);

        _handler.Requests.Count(r => r.AbsolutePath == "/search/album").Should().Be(1);
        _handler.Requests.Count(r => r.AbsolutePath == "/album/302127/tracks").Should().Be(2, "the addresses of the previews do not last");
    }

    [Test]
    public async Task GetAlbumTracks_ShouldRememberAnAlbumDeezerDoesNotHave()
    {
        _handler.Answer("/search/album", "{\"data\":[],\"total\":0}");

        (await _provider.GetAlbumTracksAsync("Nobody", "Nothing", 3)).Should().BeEmpty();
        (await _provider.GetAlbumTracksAsync("Nobody", "Nothing", 3)).Should().BeEmpty();

        _handler.Requests.Should().HaveCount(2, "the search by field then the plain one, once");
    }

    [Test]
    public async Task GetAlbumTracks_ShouldReadAnErrorInsideA200AsNothing()
    {
        _handler.Answer("/search/album", SearchJson((302127, "Discovery", "Daft Punk", 14)));
        _handler.Answer("/album/302127/tracks", """{"error":{"type":"DataException","message":"no data","code":800}}""");

        (await _provider.GetAlbumTracksAsync("Daft Punk", "Discovery", 14)).Should().BeEmpty();
    }

    [Test]
    public async Task GetAlbumTracks_ShouldThrow_WhenDeezerFails()
    {
        var act = () => _provider.GetAlbumTracksAsync("Daft Punk", "Discovery", 14);

        await act.Should().ThrowAsync<HttpRequestException>();
    }

    [Test]
    public async Task GetAlbumTracks_ShouldFail_AndRememberNothing_WhenDeezerAnswersAnErrorInA200()
    {
        var limited = true;
        _handler.Answer(
            "/search/album",
            _ => limited ? """{"error":{"type":"Exception","message":"Quota limit exceeded","code":4}}""" : SearchJson((7, "Discovery", "Daft Punk", 14)));
        _handler.Answer("/album/7/tracks", TracksJson);

        var act = () => _provider.GetAlbumTracksAsync("Daft Punk", "Discovery", 14);
        await act.Should().ThrowAsync<HttpRequestException>();

        limited = false;
        var tracks = await _provider.GetAlbumTracksAsync("Daft Punk", "Discovery", 14);

        tracks.Should().NotBeEmpty("a refused call was not remembered as an album Deezer does not have");
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, Func<Uri, string>> _answers = [];
        private readonly Lock _gate = new();

        public List<Uri> Requests { get; } = [];

        public void Answer(string path, string json) => _answers[path] = _ => json;

        public void Answer(string path, Func<Uri, string> json) => _answers[path] = json;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            lock (_gate)
            {
                Requests.Add(uri);
            }

            return Task.FromResult(_answers.TryGetValue(uri.AbsolutePath, out var answer)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer(uri), Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        }
    }
}
