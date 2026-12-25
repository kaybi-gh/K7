using System.Net;
using System.Text;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Services;

namespace K7.Clients.ComponentTests.Services;

/// <summary>The request lists of a server with pages, and of an older one that only has the whole lists.</summary>
[TestFixture]
public class MediaRequestsPageFallbackTests
{
    private const string WholeAdminList = """
        {"requestsEnabled":true,"issuesEnabled":true,"requestsTruncated":true,"requests":[],
         "demand":[{"mediaType":"Movie","externalId":"42","title":"Dune","userCount":3}],"issues":[],"serieFollows":[]}
        """;

    [TestCase(HttpStatusCode.NotFound, "application/json")]
    [TestCase(HttpStatusCode.MethodNotAllowed, "application/json")]
    [TestCase(HttpStatusCode.OK, "text/html")]
    public async Task GetAdminPage_ShouldReadTheWholeList_WhenTheServerHasNoPage(HttpStatusCode status, string contentType)
    {
        var server = new FakeServer(path => path.EndsWith("/page", StringComparison.Ordinal)
            ? Answer(status, "<html></html>", contentType)
            : Answer(HttpStatusCode.OK, WholeAdminList));

        var page = await server.Service.GetAdminMediaRequestsPageAsync(new MediaRequestsPageRequest(), 1, 50);

        page.FilteredByServer.Should().BeFalse();
        page.Truncated.Should().BeTrue();
        page.Items.Should().ContainSingle().Which.Key.Should().Be("movies-42");
        server.Paths.Should().Equal("/api/admin/media-requests/page", "/api/admin/media-requests");
    }

    [Test]
    public async Task GetMyPage_ShouldReadBothLists_WhenTheServerHasNoPage()
    {
        var server = new FakeServer(path => path.EndsWith("/page", StringComparison.Ordinal)
            ? Answer(HttpStatusCode.NotFound, "")
            : Answer(HttpStatusCode.OK, "[]"));

        var page = await server.Service.GetMyMediaRequestsPageAsync(new MediaRequestsPageRequest(), 1, 50);

        page.FilteredByServer.Should().BeFalse();
        server.Paths.Should().HaveCount(3);
    }

    [Test]
    public async Task GetAdminPage_ShouldSendTheFilters_WhenTheServerHasThePage()
    {
        var server = new FakeServer(_ => Answer(HttpStatusCode.OK, """{"items":[],"totalCount":812,"requestsEnabled":true}"""));

        var page = await server.Service.GetAdminMediaRequestsPageAsync(
            new MediaRequestsPageRequest { Kind = RequestEntryKind.Request, Status = MediaRequestStatus.Declined, Search = "du ne" }, 3, 50);

        page.FilteredByServer.Should().BeTrue();
        page.TotalCount.Should().Be(812);
        server.LastQuery.Should().Contain("kind=Request").And.Contain("status=Declined")
            .And.Contain("search=du%20ne").And.Contain("pageNumber=3").And.Contain("pageSize=50");
    }

    [Test]
    public async Task GetAdminPage_ShouldFail_WhenTheServerFails()
    {
        var server = new FakeServer(_ => Answer(HttpStatusCode.InternalServerError, ""));

        var read = () => server.Service.GetAdminMediaRequestsPageAsync(new MediaRequestsPageRequest(), 1, 50);

        await read.Should().ThrowAsync<HttpRequestException>();
        server.Paths.Should().HaveCount(1, "a server that fails is not an older one");
    }

    private static HttpResponseMessage Answer(HttpStatusCode status, string body, string contentType = "application/json") =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, contentType) };

    private sealed class FakeServer : HttpMessageHandler
    {
        private readonly Func<string, HttpResponseMessage> _answer;

        public FakeServer(Func<string, HttpResponseMessage> answer)
        {
            _answer = answer;
            Service = new K7ServerService(new HttpClient(this) { BaseAddress = new Uri("https://k7.test/") });
        }

        public K7ServerService Service { get; }
        public List<string> Paths { get; } = [];
        public string LastQuery { get; private set; } = "";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Paths.Add(request.RequestUri!.AbsolutePath);
            LastQuery = request.RequestUri.Query;
            return Task.FromResult(_answer(request.RequestUri.AbsolutePath));
        }
    }
}
