using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Enums;
using NSubstitute.ExceptionExtensions;

namespace K7.Server.Application.UnitTests.Features.Recommendations;

[TestFixture]
public class RecommendationEngineTests
{
    [Test]
    public async Task GetRecommendedMediaIdsAsync_ShouldPutFirstTheTitleSeveralSourcesAgreeOn()
    {
        var first = Substitute.For<IRecommendationSource>();
        var second = Substitute.For<IRecommendationSource>();
        using var bed = new RecommendationTestBed(first, second);
        var sharedId = bed.AddMovie("Shared");
        var onlyFirstId = bed.AddMovie("Only first");
        var onlySecondId = bed.AddMovie("Only second");
        await bed.SaveAsync();
        Returns(first, onlyFirstId, sharedId);
        Returns(second, onlySecondId, sharedId);

        var result = await bed.Engine.GetRecommendedMediaIdsAsync(bed.Query());

        // Second place in two sources beats first place in one.
        result[0].Should().Be(sharedId);
        result.Should().BeEquivalentTo([sharedId, onlyFirstId, onlySecondId]);
    }

    [Test]
    public async Task GetRecommendedMediaIdsAsync_ShouldKeepOtherSources_WhenOneFails()
    {
        var failing = Substitute.For<IRecommendationSource>();
        var working = Substitute.For<IRecommendationSource>();
        using var bed = new RecommendationTestBed(failing, working);
        var movieId = bed.AddMovie("Movie");
        await bed.SaveAsync();
        failing.Weight.Returns(1);
        failing.GetCandidatesAsync(bed.UserId, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("down"));
        Returns(working, movieId);

        var result = await bed.Engine.GetRecommendedMediaIdsAsync(bed.Query());

        result.Should().Equal(movieId);
    }

    [Test]
    public async Task GetRecommendedMediaIdsAsync_ShouldKeepOnlyRequestedMediaTypes()
    {
        var source = Substitute.For<IRecommendationSource>();
        using var bed = new RecommendationTestBed(source);
        var movieId = bed.AddMovie("Movie");
        var (serieId, _) = bed.AddSerie("Serie");
        var (albumId, _) = bed.AddAlbum("Album");
        await bed.SaveAsync();
        Returns(source, movieId, serieId, albumId);

        var result = await bed.Engine.GetRecommendedMediaIdsAsync(bed.Query([MediaType.Serie]));

        result.Should().Equal(serieId);
    }

    [Test]
    public async Task GetRecommendedMediaIdsAsync_ShouldLeaveOutTitle_WhenUserExcludedIt()
    {
        var source = Substitute.For<IRecommendationSource>();
        using var bed = new RecommendationTestBed(source);
        var keptId = bed.AddMovie("Kept");
        var hiddenId = bed.AddMovie("Hidden");
        bed.Context.UserMediaExclusions.Add(new Domain.Entities.Users.UserMediaExclusion
        {
            Id = Guid.NewGuid(),
            UserId = bed.UserId,
            MediaId = hiddenId,
            IsSelfExcluded = true
        });
        await bed.SaveAsync();
        Returns(source, hiddenId, keptId);

        var result = await bed.Engine.GetRecommendedMediaIdsAsync(bed.Query());

        result.Should().Equal(keptId);
    }

    [Test]
    public async Task GetRecommendedMediaIdsAsync_ShouldProposeUnplayedTitle_WhenItMatchesTheTasteOfTheUser()
    {
        using var bed = new RecommendationTestBed();
        string[] western = ["Western"];
        bed.AddCompletedState(bed.AddMovie("Watched 1", western));
        bed.AddCompletedState(bed.AddMovie("Watched 2", western));
        var unseenWesternId = bed.AddMovie("Unseen western", western);
        bed.AddMovie("Unseen comedy", ["Comedy"]);
        await bed.SaveAsync();

        var result = await bed.Engine.GetRecommendedMediaIdsAsync(bed.Query());

        // No provider list exists here: the taste profile alone finds the title.
        result.Should().Equal(unseenWesternId);
    }

    [Test]
    public async Task GetRecommendedMediaIdsAsync_ShouldProposeOtherAlbumOfPlayedArtist()
    {
        using var bed = new RecommendationTestBed();
        var artistId = bed.AddArtist("Artist");
        var (_, playedTracks) = bed.AddAlbum("Played", artistId);
        var (unplayedAlbumId, _) = bed.AddAlbum("Unplayed", artistId);
        bed.AddAlbum("Someone else", bed.AddArtist("Other"));
        bed.AddCompletedState(playedTracks[0], playCount: 5);
        await bed.SaveAsync();

        var result = await bed.Engine.GetRecommendedMediaIdsAsync(bed.Query());

        result.Should().Equal(unplayedAlbumId);
    }

    [Test]
    public async Task GetRecommendedMediaIdsAsync_ShouldRankDislikedGenreLast()
    {
        using var bed = new RecommendationTestBed();
        string[] likedAndHorror = ["Thriller", "Horror"];
        bed.AddCompletedState(bed.AddMovie("Liked 1", ["Thriller"]));
        bed.AddCompletedState(bed.AddMovie("Liked 2", ["Thriller"]));
        var dislikedId = bed.AddMovie("Disliked", ["Horror"]);
        bed.AddCompletedState(dislikedId);
        bed.AddRating(dislikedId, 1);
        var thrillerId = bed.AddMovie("Unseen thriller", ["Thriller"]);
        var horrorThrillerId = bed.AddMovie("Unseen horror thriller", likedAndHorror);
        await bed.SaveAsync();

        var result = await bed.Engine.GetRecommendedMediaIdsAsync(bed.Query());

        result[0].Should().Be(thrillerId);
        result.Should().NotContain(dislikedId);
        result.ToList().IndexOf(horrorThrillerId).Should().NotBe(0);
    }

    private static void Returns(IRecommendationSource source, params Guid[] mediaIds)
    {
        source.Weight.Returns(1);
        IReadOnlyList<RecommendationCandidate> candidates = mediaIds
            .Select((id, index) => new RecommendationCandidate(id, mediaIds.Length - index))
            .ToList();
        source.GetCandidatesAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(candidates);
    }
}
