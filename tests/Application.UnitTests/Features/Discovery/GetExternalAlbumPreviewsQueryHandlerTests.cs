using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Queries.GetExternalAlbumPreviews;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.Discovery;

[TestFixture]
public class GetExternalAlbumPreviewsQueryHandlerTests
{
    private const string ArtistId = "056e4f3e-d505-4dad-8ec1-d04f521cbb56";
    private const string AlbumId = "48117b90-a16e-34ca-a514-19c702df1158";

    private DiscoveryTestBed _bed = null!;
    private IMusicPreviewProvider _previews = null!;
    private GetExternalAlbumPreviewsQueryHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _previews = Substitute.For<IMusicPreviewProvider>();
        _previews.Name.Returns("Deezer");
        _handler = new GetExternalAlbumPreviewsQueryHandler(
            _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _previews, NullLogger<GetExternalAlbumPreviewsQueryHandler>.Instance);

        var album = _bed.AddMusicAlbum(AlbumId, "Discovery", ArtistId);
        _bed.MusicProvider.GetDetailsAsync(MediaType.MusicAlbum, AlbumId, Arg.Any<CancellationToken>())
            .Returns(new ExternalTitleDetails(album, [], null, null, null, null, null, Tracks:
            [
                new ExternalTrack(1, "One More Time", 320),
                new ExternalTrack(2, "Aerodynamic", 207),
                new ExternalTrack(3, "Digital Love", 301)
            ]));
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private Task<ExternalAlbumPreviewsDto> AskAsync() =>
        _handler.Handle(new GetExternalAlbumPreviewsQuery(AlbumId), CancellationToken.None);

    private void Found(params MusicPreviewTrack[] tracks) =>
        _previews.GetAlbumTracksAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<MusicPreviewTrack>>(tracks));

    [Test]
    public async Task Handle_ShouldGiveThePreviewOfEachTrackTheServiceHas_ByThePositionOfTheTrack()
    {
        Found(new MusicPreviewTrack(1, 1, "One More Time", "https://p/1.mp3"), new MusicPreviewTrack(1, 3, "Digital Love", "https://p/3.mp3"));

        var previews = await AskAsync();

        previews.Source.Should().Be("Deezer");
        previews.Tracks.Select(t => (t.Position, t.Url)).Should().Equal((1, "https://p/1.mp3"), (3, "https://p/3.mp3"));
        await _previews.Received(1).GetAlbumTracksAsync("Daft Punk", "Discovery", 3, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ShouldGiveNothing_AndAskNobody_WhenThePreviewsAreOff()
    {
        _bed.Settings = _bed.Settings with { MusicPreviewsEnabled = false };

        var previews = await AskAsync();

        previews.Tracks.Should().BeEmpty();
        previews.Source.Should().BeNull();
        await _previews.DidNotReceiveWithAnyArgs().GetAlbumTracksAsync(default!, default!, default, default);
    }

    [Test]
    public async Task Handle_ShouldGiveNothing_WhenTheServiceDoesNotAnswer()
    {
        _previews.GetAlbumTracksAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns<Task<IReadOnlyList<MusicPreviewTrack>>>(_ => throw new HttpRequestException("away"));

        var previews = await AskAsync();

        previews.Tracks.Should().BeEmpty();
    }

    [Test]
    public async Task Handle_ShouldGiveNothing_WhenNoTrackOfTheServiceIsOneOfTheAlbum()
    {
        Found(new MusicPreviewTrack(1, 1, "Another Song", "https://p/1.mp3"));

        var previews = await AskAsync();

        previews.Tracks.Should().BeEmpty();
        previews.Source.Should().BeNull();
    }

    [Test]
    public async Task Handle_ShouldGiveNothing_ForAnAlbumTheProviderDoesNotKnow()
    {
        var previews = await _handler.Handle(
            new GetExternalAlbumPreviewsQuery("99999999-a16e-34ca-a514-19c702df1158"), CancellationToken.None);

        previews.Tracks.Should().BeEmpty();
        await _previews.DidNotReceiveWithAnyArgs().GetAlbumTracksAsync(default!, default!, default, default);
    }

    [Test]
    public async Task Handle_ShouldRefuseAnAccountThatMayNotBrowse()
    {
        // A guest keeps no collection: titles outside the catalog stay closed to it.
        _bed.SetRole(Roles.Guest);

        var act = AskAsync;

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }
}
