using K7.Server.Infrastructure.MediaProcessing.MetadataProvider;
using TMDbLib.Objects.General;

namespace K7.Server.Application.UnitTests.Features.Metadata;

[TestFixture]
public class TmdbExternalIdsTests
{
    [Test]
    public void BuildSerieExternalIds_ShouldStoreTheTmdbNumber_WhenTheSerieWasAskedForByItsImdbId()
    {
        var ids = TMDbSerieMetadataProvider.BuildSerieExternalIds(
            64840,
            new ExternalIdsTvShow { ImdbId = "tt5332206", TvdbId = 305167 });

        ids.Select(i => (i.ProviderName, i.Value)).Should().Equal(
            ("tmdb", "64840"), ("imdb", "tt5332206"), ("tvdb", "305167"));
    }

    [Test]
    public void BuildSerieExternalIds_ShouldGiveOnlyTheTmdbNumber_WhenTmdbKnowsNoOtherId()
    {
        var ids = TMDbSerieMetadataProvider.BuildSerieExternalIds(64840, externalIds: null);

        ids.Should().ContainSingle(i => i.ProviderName == "tmdb" && i.Value == "64840");
    }

    [Test]
    public void BuildMovieExternalIds_ShouldStoreTheTmdbNumber_WhenTheMovieWasAskedForByItsImdbId()
    {
        var ids = TMDbMetadataProvider.BuildMovieExternalIds(603, "tt0133093");

        ids.Select(i => (i.ProviderName, i.Value)).Should().Equal(("tmdb", "603"), ("imdb", "tt0133093"));
    }
}
