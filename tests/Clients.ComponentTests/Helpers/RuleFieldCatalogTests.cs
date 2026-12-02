using K7.Clients.Shared.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Rules;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class RuleFieldCatalogTests
{
    [Test]
    public void GetDescriptors_Movie_ShouldExposeTypedInputs()
    {
        var descriptors = RuleFieldCatalog.GetDescriptors(MediaType.Movie);
        var byName = descriptors.ToDictionary(d => d.FieldName);

        byName[nameof(DynamicPlaylistField.IsCompleted)].ValueType.Should().Be(RuleFieldValueType.Boolean);
        byName[nameof(DynamicPlaylistField.IsCompleted)].Options.Should().NotBeNullOrEmpty();

        byName[nameof(DynamicPlaylistField.OriginalLanguage)].ValueType.Should().Be(RuleFieldValueType.Language);
        byName[nameof(DynamicPlaylistField.ActorName)].ValueType.Should().Be(RuleFieldValueType.Search);
        byName[nameof(DynamicPlaylistField.Genre)].ValueType.Should().Be(RuleFieldValueType.Search);
        byName[nameof(DynamicPlaylistField.Title)].ValueType.Should().Be(RuleFieldValueType.Search);
        byName[nameof(RestrictionField.ContentRating)].ValueType.Should().Be(RuleFieldValueType.Search);
        byName["Studio"].ValueType.Should().Be(RuleFieldValueType.Search);
        byName[nameof(DynamicPlaylistField.Year)].ValueType.Should().Be(RuleFieldValueType.Number);
    }

    [Test]
    public void GetDescriptors_MusicTrack_ShouldExposeSearchableArtistAndGenre()
    {
        var byName = RuleFieldCatalog.GetDescriptors(MediaType.MusicTrack)
            .ToDictionary(d => d.FieldName);

        byName[nameof(DynamicPlaylistField.ArtistName)].ValueType.Should().Be(RuleFieldValueType.Search);
        byName[nameof(DynamicPlaylistField.Genre)].ValueType.Should().Be(RuleFieldValueType.Search);
        byName[nameof(DynamicPlaylistField.Title)].ValueType.Should().Be(RuleFieldValueType.Search);
        byName[nameof(DynamicPlaylistField.AlbumTitle)].ValueType.Should().Be(RuleFieldValueType.Search);
    }

    [Test]
    public void GetDescriptors_Serie_ShouldIncludeActorName()
    {
        var descriptors = RuleFieldCatalog.GetDescriptors(MediaType.Serie);
        descriptors.Select(d => d.FieldName).Should().Contain(nameof(DynamicPlaylistField.ActorName));
    }

    [Test]
    public void GetDescriptors_Serie_ShouldIncludeOriginalLanguage()
    {
        var descriptor = RuleFieldCatalog
            .GetDescriptors(MediaType.Serie)
            .Single(d => d.FieldName == nameof(DynamicPlaylistField.OriginalLanguage));

        descriptor.ValueType.Should().Be(RuleFieldValueType.Language);
    }

    [TestCase(nameof(RestrictionField.ContentRating))]
    [TestCase("Studio")]
    [TestCase(nameof(DynamicPlaylistField.ActorName))]
    [TestCase(nameof(DynamicPlaylistField.OriginalLanguage))]
    public void GetAllDescriptors_ShouldScopeFieldToMoviesAndSeries(string fieldName)
    {
        GetFamilies(fieldName).Should().Equal(RuleFieldMediaFamily.Movies, RuleFieldMediaFamily.Series);
    }

    [Test]
    public void GetAllDescriptors_ShouldScopeNetworkToSeries()
    {
        GetFamilies("Network").Should().Equal(RuleFieldMediaFamily.Series);
    }

    [TestCase(nameof(DynamicPlaylistField.ArtistName))]
    [TestCase(nameof(DynamicPlaylistField.AlbumTitle))]
    [TestCase(nameof(DynamicPlaylistField.TrackNumber))]
    [TestCase(nameof(DynamicPlaylistField.DiscNumber))]
    [TestCase(nameof(DynamicPlaylistField.Duration))]
    public void GetAllDescriptors_ShouldScopeFieldToMusic(string fieldName)
    {
        GetFamilies(fieldName).Should().Equal(RuleFieldMediaFamily.Music);
    }

    [TestCase(nameof(DynamicPlaylistField.Title))]
    [TestCase(nameof(DynamicPlaylistField.Genre))]
    [TestCase(nameof(DynamicPlaylistField.Year))]
    [TestCase(nameof(RestrictionField.ReleaseYear))]
    [TestCase(nameof(DynamicPlaylistField.Rating))]
    [TestCase(nameof(DynamicPlaylistField.PlayCount))]
    [TestCase(nameof(DynamicPlaylistField.DateAdded))]
    [TestCase(nameof(DynamicPlaylistField.LastPlayed))]
    [TestCase(nameof(DynamicPlaylistField.IsCompleted))]
    public void GetAllDescriptors_ShouldLeaveCommonFieldUnscoped(string fieldName)
    {
        GetFamilies(fieldName).Should().BeEmpty();
    }

    [Test]
    public void GetDescriptors_ShouldGiveFieldTheSameScope_WhateverTheMediaType()
    {
        var all = RuleFieldCatalog.GetAllDescriptors().ToDictionary(d => d.FieldName, d => d.MediaFamilies);

        foreach (var mediaType in Enum.GetValues<MediaType>())
        {
            foreach (var descriptor in RuleFieldCatalog.GetDescriptors(mediaType))
                descriptor.MediaFamilies.Should().Equal(all[descriptor.FieldName]);
        }
    }

    [Test]
    public void GetDescriptors_Movie_OriginalLanguage_ShouldNotAllowContains()
    {
        var descriptor = RuleFieldCatalog
            .GetDescriptors(MediaType.Movie)
            .Single(d => d.FieldName == nameof(DynamicPlaylistField.OriginalLanguage));

        descriptor.Operators.Should().NotContain(RuleOperator.Contains);
        descriptor.Operators.Should().Contain(RuleOperator.Equals);
    }

    [Test]
    public void GetDescriptors_Movie_ShouldNotIncludeMusicFields()
    {
        var descriptors = RuleFieldCatalog.GetDescriptors(MediaType.Movie);
        descriptors.Select(d => d.FieldName).Should().NotContain(nameof(DynamicPlaylistField.AlbumTitle));
        descriptors.Select(d => d.FieldName).Should().NotContain(nameof(DynamicPlaylistField.ArtistName));
    }

    [Test]
    public void GetAllDescriptors_ShouldIncludeReleaseYear()
    {
        RuleFieldCatalog.GetAllDescriptors()
            .Select(d => d.FieldName)
            .Should()
            .Contain(nameof(RestrictionField.ReleaseYear));
    }

    private static IReadOnlyList<RuleFieldMediaFamily> GetFamilies(string fieldName) =>
        RuleFieldCatalog.GetAllDescriptors().Single(d => d.FieldName == fieldName).MediaFamilies;

    [Test]
    public void Sanitize_ShouldRemoveInvalidFields()
    {
        var filter = new RuleGroupDto
        {
            MatchCondition = RuleMatchCondition.All,
            Items =
            [
                new ConditionRuleItemDto
                {
                    Field = nameof(DynamicPlaylistField.AlbumTitle),
                    Operator = RuleOperator.Equals,
                    Value = "Test"
                },
                new ConditionRuleItemDto
                {
                    Field = nameof(DynamicPlaylistField.Title),
                    Operator = RuleOperator.Contains,
                    Value = "Movie"
                }
            ]
        };

        var allowed = RuleFieldCatalog.GetDescriptors(MediaType.Movie)
            .Select(d => d.FieldName)
            .ToHashSet(StringComparer.Ordinal);

        var sanitized = RuleFieldCatalog.Sanitize(filter, allowed);

        sanitized.Items.Should().HaveCount(1);
        ((ConditionRuleItemDto)sanitized.Items[0]).Field.Should().Be(nameof(DynamicPlaylistField.Title));
    }
}
