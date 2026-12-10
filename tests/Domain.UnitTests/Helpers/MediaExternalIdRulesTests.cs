using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Metadatas.External;
using K7.Server.Domain.Helpers;

namespace K7.Server.Domain.UnitTests.Helpers;

public class MediaExternalIdRulesTests
{
    [TestCase("tmdb", "64840", true)]
    [TestCase("TMDB", "64840", true)]
    [TestCase("tmdb", "tt5332206", false)]
    [TestCase("tmdb", "0", false)]
    [TestCase("tmdb", "-3", false)]
    [TestCase("tmdb", "064840", false)]
    [TestCase("tmdb", " 64840", false)]
    [TestCase("tmdb", "", false)]
    [TestCase("imdb", "tt5332206", true)]
    [TestCase("tvdb", "305167", true)]
    [TestCase("", "305167", false)]
    public void IsValid_ShouldAcceptOnlyTmdbNumbers_WhenTheProviderIsTmdb(string provider, string value, bool expected)
    {
        MediaExternalIdRules.IsValid(provider, value).Should().Be(expected);
    }

    [TestCase("tmdb", true)]
    [TestCase(" TMDb ", true)]
    [TestCase("imdb", false)]
    [TestCase(null, false)]
    public void IsTmdbProvider_ShouldNameTheIdsKeptAsTmdbIds(string? provider, bool expected)
    {
        MediaExternalIdRules.IsTmdbProvider(provider).Should().Be(expected);
    }

    [Test]
    public void Merge_ShouldLeaveOutTheValue_WhenItIsNotATmdbNumber()
    {
        var ids = new List<ExternalId>();

        MediaExternalIdRules.Merge(ids, "tmdb", "tt5332206").Should().BeFalse();

        ids.Should().BeEmpty();
    }

    [Test]
    public void Merge_ShouldReplaceTheTmdbId_WhenTheStoredOneIsAnImdbId()
    {
        var ids = new List<ExternalId> { new() { ProviderName = "tmdb", Value = "tt5332206" } };

        MediaExternalIdRules.Merge(ids, "tmdb", "64840").Should().BeTrue();

        ids.Should().ContainSingle().Which.Value.Should().Be("64840");
    }

    [Test]
    public void Merge_ShouldKeepTheStoredId_WhenItIsValid()
    {
        var ids = new List<ExternalId> { new() { ProviderName = "tmdb", Value = "64840" } };

        MediaExternalIdRules.Merge(ids, "tmdb", "1396").Should().BeFalse();

        ids.Should().ContainSingle().Which.Value.Should().Be("64840");
    }

    [Test]
    public void Replace_ShouldKeepTheTmdbId_WhenTheNewIdsOfTheSameTitleNameNone()
    {
        var ids = new List<ExternalId>
        {
            new() { ProviderName = "tvdb", Value = "305167" },
            new() { ProviderName = "tmdb", Value = "64840" },
            new() { ProviderName = "federation", Value = "peer:1" }
        };

        MediaExternalIdRules.Replace(ids,
        [
            new ExternalId { ProviderName = "tvdb", Value = "305167" },
            new ExternalId { ProviderName = "imdb", Value = "tt5332206" }
        ]).Should().BeTrue();

        ids.Select(i => (i.ProviderName, i.Value)).Should().BeEquivalentTo(
            [("tvdb", "305167"), ("imdb", "tt5332206"), ("tmdb", "64840"), ("federation", "peer:1")]);
    }

    [Test]
    public void Replace_ShouldDropTheOldIds_WhenTheNewIdsAreOfAnotherTitle()
    {
        var ids = new List<ExternalId>
        {
            new() { ProviderName = "tvdb", Value = "1" },
            new() { ProviderName = "tmdb", Value = "2" }
        };

        MediaExternalIdRules.Replace(ids, [new ExternalId { ProviderName = "tvdb", Value = "305167" }]);

        ids.Select(i => (i.ProviderName, i.Value)).Should().Equal(("tvdb", "305167"));
    }

    [Test]
    public void Replace_ShouldDropAStoredImdbIdUnderTmdb_WhenTheNewIdsNameNoTmdbId()
    {
        var ids = new List<ExternalId>
        {
            new() { ProviderName = "tvdb", Value = "305167" },
            new() { ProviderName = "tmdb", Value = "tt5332206" }
        };

        MediaExternalIdRules.Replace(ids, [new ExternalId { ProviderName = "tvdb", Value = "305167" }]);

        ids.Select(i => (i.ProviderName, i.Value)).Should().Equal(("tvdb", "305167"));
    }

    [Test]
    public void ApplyMetadata_ShouldStoreTheTmdbNumber_WhenTheSerieHeldAnImdbIdUnderTmdb()
    {
        var serie = new Serie { Title = "Signal" };
        serie.ExternalIds.Add(new ExternalId { ProviderName = "tvdb", Value = "305167" });
        serie.ExternalIds.Add(new ExternalId { ProviderName = "imdb", Value = "tt5332206" });
        serie.ExternalIds.Add(new ExternalId { ProviderName = "tmdb", Value = "tt5332206" });

        serie.ApplyMetadata(new ExternalSerieMetadata
        {
            Title = "Signal",
            ExternalIds =
            [
                new ExternalId { ProviderName = "tmdb", Value = "64840" },
                new ExternalId { ProviderName = "imdb", Value = "tt5332206" },
                new ExternalId { ProviderName = "tvdb", Value = "305167" }
            ]
        });

        serie.ExternalIds.Should().ContainSingle(e => e.ProviderName == "tmdb").Which.Value.Should().Be("64840");
    }

    [Test]
    public void ApplyMetadata_ShouldNeverStoreAnImdbIdUnderTmdb()
    {
        var serie = new Serie { Title = "Signal" };

        serie.ApplyMetadata(new ExternalSerieMetadata
        {
            Title = "Signal",
            ExternalIds =
            [
                new ExternalId { ProviderName = "tvdb", Value = "305167" },
                new ExternalId { ProviderName = "imdb", Value = "tt5332206" },
                new ExternalId { ProviderName = "tmdb", Value = "tt5332206" }
            ]
        });

        serie.ExternalIds.Should().NotContain(e => e.ProviderName == "tmdb");
    }

    [Test]
    public void ApplyMetadata_ShouldLeaveTheIds_WhenTheFieldIsLocked()
    {
        var serie = new Serie { Title = "Signal" };
        serie.ExternalIds.Add(new ExternalId { ProviderName = "tmdb", Value = "tt5332206" });
        serie.LockField(nameof(Serie.ExternalIds));

        serie.ApplyMetadata(new ExternalSerieMetadata
        {
            Title = "Signal",
            ExternalIds = [new ExternalId { ProviderName = "tmdb", Value = "64840" }]
        });

        serie.ExternalIds.Should().ContainSingle().Which.Value.Should().Be("tt5332206");
    }
}
