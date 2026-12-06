using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Medias.Queries.GetMediaSuggestions;
using K7.Server.Application.Features.Recommendations.Services;
using K7.Server.Application.UnitTests.Features.Recommendations;

namespace K7.Server.Application.UnitTests.Features.Medias.Queries;

[TestFixture]
public class GetMediaSuggestionsQueryHandlerTests
{
    private RecommendationTestBed _bed = null!;
    private IUser _user = null!;
    private Guid _titleId;
    private Guid _olderId;
    private Guid _newerId;
    private Guid _directorId;

    [SetUp]
    public async Task SetUp()
    {
        _bed = new RecommendationTestBed();
        _user = Substitute.For<IUser>();
        _user.GetIdAsync(Arg.Any<CancellationToken>()).Returns(_bed.UserId);

        _directorId = _bed.AddPerson("Jane Doe");
        _titleId = _bed.AddMovie("Title", year: 2020);
        _olderId = _bed.AddMovie("Older", year: 1999);
        _newerId = _bed.AddMovie("Newer", year: 2015);
        foreach (var movie in (Guid[])[_titleId, _olderId, _newerId])
            _bed.AddDirector(movie, _directorId);
        await _bed.SaveAsync();
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task Handle_ShouldReturnBothRows_WhenThePageShowsThem()
    {
        var result = await CreateHandler().Handle(new GetMediaSuggestionsQuery { MediaId = _titleId }, CancellationToken.None);

        result.Similar.Select(m => m.Id).Should().BeEquivalentTo([_olderId, _newerId]);
        result.SamePerson.Should().NotBeNull();
        result.SamePerson!.PersonId.Should().Be(_directorId);
        result.SamePerson.PersonName.Should().Be("Jane Doe");
        result.SamePerson.Items.Select(m => m.Id).Should().Equal(_newerId, _olderId);
    }

    [Test]
    public async Task Handle_ShouldNotComputeARow_WhenThePageHidesIt()
    {
        var handler = CreateHandler();

        var withoutSimilar = await handler.Handle(
            new GetMediaSuggestionsQuery { MediaId = _titleId, IncludeSimilar = false }, CancellationToken.None);
        var withoutSamePerson = await handler.Handle(
            new GetMediaSuggestionsQuery { MediaId = _titleId, IncludeSamePerson = false }, CancellationToken.None);

        withoutSimilar.Similar.Should().BeEmpty();
        withoutSimilar.SamePerson.Should().NotBeNull();
        withoutSamePerson.Similar.Should().NotBeEmpty();
        withoutSamePerson.SamePerson.Should().BeNull();
    }

    [Test]
    public async Task Handle_ShouldCapTheRows_OnThePageSize()
    {
        var result = await CreateHandler().Handle(
            new GetMediaSuggestionsQuery { MediaId = _titleId, PageSize = 1 }, CancellationToken.None);

        result.Similar.Should().ContainSingle();
        result.SamePerson!.Items.Should().ContainSingle().Which.Id.Should().Be(_newerId);
    }

    [Test]
    public async Task Handle_ShouldReturnNothing_WhenNoUserIsSignedIn()
    {
        _user.GetIdAsync(Arg.Any<CancellationToken>()).Returns((Guid?)null);

        var result = await CreateHandler().Handle(new GetMediaSuggestionsQuery { MediaId = _titleId }, CancellationToken.None);

        result.Similar.Should().BeEmpty();
        result.SamePerson.Should().BeNull();
    }

    private GetMediaSuggestionsQueryHandler CreateHandler() =>
        new(
            _bed.Context,
            _user,
            new MediaSimilarityService(
                _bed.Context,
                _bed.Engine,
                _bed.ProviderSource,
                new ServerActivityPrivacy(_bed.Context, _bed.Cache)));
}
