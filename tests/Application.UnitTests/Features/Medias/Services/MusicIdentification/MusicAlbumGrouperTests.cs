using K7.Server.Application.Features.Medias.Services.MusicIdentification;
using static K7.Server.Application.UnitTests.Features.Medias.Services.MusicIdentification.MusicEvidenceBuilder;

namespace K7.Server.Application.UnitTests.Features.Medias.Services.MusicIdentification;

[TestFixture]
public class MusicAlbumGrouperTests
{
    [Test]
    public void Group_ShouldKeepOneAlbum_WhenTrackArtistsDifferAndAlbumArtistTagIsMissing()
    {
        var files = new[]
        {
            Track("Daft Punk", "Random Access Memories", "01 - Give Life Back to Music",
                Tags("Give Life Back to Music", "Random Access Memories", artist: "Daft Punk", track: 1)),
            Track("Daft Punk", "Random Access Memories", "08 - Get Lucky",
                Tags("Get Lucky", "Random Access Memories", artist: "Daft Punk feat. Pharrell Williams", track: 8)),
            Track("Daft Punk", "Random Access Memories", "06 - Lose Yourself to Dance",
                Tags("Lose Yourself to Dance", "Random Access Memories", artist: "Daft Punk feat. Pharrell Williams", track: 6)),
            Track("Daft Punk", "Random Access Memories", "03 - Giorgio by Moroder",
                Tags("Giorgio by Moroder", "Random Access Memories", artist: "Daft Punk", track: 3))
        };

        var groups = MusicAlbumGrouper.Group(files);

        groups.Should().ContainSingle();
        groups[0].Files.Should().HaveCount(4);
        groups[0].Evidence.AlbumName.Should().Be("Random Access Memories");
        groups[0].Evidence.AlbumArtist.Should().Be("Daft Punk");
        groups[0].Evidence.IsCompilation.Should().BeFalse();
    }

    [Test]
    public void Group_ShouldKeepOneAlbum_WhenAlbumTagsDifferOnlyByCaseOrEdition()
    {
        var files = new[]
        {
            Track("Birdy", "Fire Within", "01 - Wings", Tags("Wings", "Fire Within", "Birdy", track: 1)),
            Track("Birdy", "Fire Within", "02 - Heart of Gold", Tags("Heart of Gold", "fire within", "Birdy", track: 2)),
            Track("Birdy", "Fire Within", "03 - Light Me Up", Tags("Light Me Up", "Fire Within (Deluxe)", "Birdy", track: 3))
        };

        var groups = MusicAlbumGrouper.Group(files);

        groups.Should().ContainSingle();
        groups[0].Evidence.AlbumName.Should().Be("Fire Within");
    }

    [Test]
    public void Group_ShouldUseVariousArtists_WhenManyArtistsShareAnAlbumWithoutAlbumArtistTag()
    {
        var files = new[]
        {
            Track("Compilations", "Summer Hits", "01 - A", Tags("A", "Summer Hits", artist: "Artist One", track: 1)),
            Track("Compilations", "Summer Hits", "02 - B", Tags("B", "Summer Hits", artist: "Artist Two", track: 2)),
            Track("Compilations", "Summer Hits", "03 - C", Tags("C", "Summer Hits", artist: "Artist Three", track: 3)),
            Track("Compilations", "Summer Hits", "04 - D", Tags("D", "Summer Hits", artist: "Artist Four", track: 4))
        };

        var groups = MusicAlbumGrouper.Group(files);

        groups.Should().ContainSingle();
        groups[0].Evidence.AlbumArtist.Should().Be(MusicAlbumGrouper.VariousArtists);
        groups[0].Evidence.IsCompilation.Should().BeTrue();
    }

    [Test]
    public void Group_ShouldUseVariousArtists_WhenCompilationFlagIsSetOnMostFiles()
    {
        var files = new[]
        {
            Track("OST", "Soundtrack", "01 - A", Tags("A", "Soundtrack", artist: "Composer", track: 1, compilation: true)),
            Track("OST", "Soundtrack", "02 - B", Tags("B", "Soundtrack", artist: "Composer", track: 2, compilation: true)),
            Track("OST", "Soundtrack", "03 - C", Tags("C", "Soundtrack", artist: "Singer", track: 3, compilation: true))
        };

        var groups = MusicAlbumGrouper.Group(files);

        groups[0].Evidence.AlbumArtist.Should().Be(MusicAlbumGrouper.VariousArtists);
    }

    [Test]
    public void Group_ShouldPreferExplicitAlbumArtistTag_WhenAtLeastOneFileCarriesIt()
    {
        var files = new[]
        {
            Track("Queen", "Greatest Hits", "01 - A", Tags("A", "Greatest Hits", "Queen", "Queen & David Bowie", track: 1)),
            Track("Queen", "Greatest Hits", "02 - B", Tags("B", "Greatest Hits", artist: "Freddie Mercury", track: 2)),
            Track("Queen", "Greatest Hits", "03 - C", Tags("C", "Greatest Hits", artist: "Brian May", track: 3))
        };

        var groups = MusicAlbumGrouper.Group(files);

        groups[0].Evidence.AlbumArtist.Should().Be("Queen");
    }

    [Test]
    public void Group_ShouldFoldDiscFolders_WhenAlbumIsSplitInDiscSubfolders()
    {
        var files = new[]
        {
            Track("Supertramp", "Breakfast in America", "01 - Gone Hollywood",
                Tags("Gone Hollywood", "Breakfast in America", "Supertramp", track: 1), discFolder: "Disc 1"),
            Track("Supertramp", "Breakfast in America", "01 - School",
                Tags("School", "Breakfast in America", "Supertramp", track: 1), discFolder: "Disc 2")
        };

        var groups = MusicAlbumGrouper.Group(files);

        groups.Should().ContainSingle();
        groups[0].Evidence.DiscCount.Should().Be(2);
        groups[0].Evidence.Tracks.Select(t => t.DiscNumber).Should().Equal(1, 2);
    }

    [Test]
    public void Group_ShouldSeparateFolders_WhenTwoFoldersCarryTheSameAlbumTag()
    {
        var files = new[]
        {
            Track("Birdy", "Fire Within", "01 - Wings", Tags("Wings", "Fire Within", "Birdy", track: 1)),
            Track("Birdy", "Fire Within (Deluxe)", "01 - Wings", Tags("Wings", "Fire Within", "Birdy", track: 1))
        };

        var groups = MusicAlbumGrouper.Group(files);

        groups.Should().HaveCount(2);
    }

    [Test]
    public void Group_ShouldSplitFolder_WhenFilesCarryDifferentEmbeddedReleaseIds()
    {
        var files = new[]
        {
            Track("Mix", "Loose", "01 - A", Tags("A", "Album One", "X", track: 1, releaseGroupId: "rg-1")),
            Track("Mix", "Loose", "02 - B", Tags("B", "Album One", "X", track: 2, releaseGroupId: "rg-1")),
            Track("Mix", "Loose", "01 - C", Tags("C", "Album Two", "Y", track: 1, releaseGroupId: "rg-2"))
        };

        var groups = MusicAlbumGrouper.Group(files);

        groups.Should().HaveCount(2);
        groups.Select(g => g.Evidence.MusicBrainzReleaseGroupId).Should().BeEquivalentTo(["rg-1", "rg-2"]);
    }

    [Test]
    public void Group_ShouldSplitFolder_WhenTwoAlbumsClaimTheSameTrackSlots()
    {
        var files = new[]
        {
            Track("Mix", "Downloads", "01 - A", Tags("A", "Album One", "X", track: 1)),
            Track("Mix", "Downloads", "02 - B", Tags("B", "Album One", "X", track: 2)),
            Track("Mix", "Downloads", "01 - C", Tags("C", "Album Two", "Y", track: 1)),
            Track("Mix", "Downloads", "02 - D", Tags("D", "Album Two", "Y", track: 2))
        };

        var groups = MusicAlbumGrouper.Group(files);

        groups.Should().HaveCount(2);
        groups.Select(g => g.Evidence.AlbumName).Should().BeEquivalentTo(["Album One", "Album Two"]);
        groups.Should().OnlyContain(g => !g.Evidence.TagsAndFolderDisagree);
    }

    [Test]
    public void Group_ShouldNotSplitFolder_WhenOnlyOneTrackHasAnOddAlbumTag()
    {
        var files = new[]
        {
            Track("X", "Album One", "01 - A", Tags("A", "Album One", "X", track: 1)),
            Track("X", "Album One", "02 - B", Tags("B", "Album One", "X", track: 2)),
            Track("X", "Album One", "03 - C", Tags("C", "Best Of", "X", track: 3))
        };

        var groups = MusicAlbumGrouper.Group(files);

        groups.Should().ContainSingle();
        groups[0].Evidence.AlbumName.Should().Be("Album One");
    }

    [Test]
    public void Group_ShouldSplitFolder_WhenUnnumberedSinglesHaveNoDominantAlbum()
    {
        var files = new[]
        {
            Track("Mix", "Singles", "A", Tags("A", "Single A", "One")),
            Track("Mix", "Singles", "B", Tags("B", "Single B", "Two")),
            Track("Mix", "Singles", "C", Tags("C", "Single C", "Three"))
        };

        var groups = MusicAlbumGrouper.Group(files);

        groups.Should().HaveCount(3);
    }

    [Test]
    public void Group_ShouldFallBackToFolderNames_WhenFilesHaveNoTags()
    {
        var files = new[]
        {
            Track("Birdy", "Fire Within", "01 - Wings"),
            Track("Birdy", "Fire Within", "02 - Heart of Gold")
        };

        var groups = MusicAlbumGrouper.Group(files);

        groups.Should().ContainSingle();
        groups[0].Evidence.AlbumName.Should().Be("Fire Within");
        groups[0].Evidence.AlbumArtist.Should().Be("Birdy");
        groups[0].Evidence.TagAlbum.Should().BeNull();
        groups[0].Evidence.Tracks.Select(t => t.Title).Should().Equal("Wings", "Heart of Gold");
    }

    [Test]
    public void Group_ShouldFallBackToFolderNames_WhenTagsArePlaceholders()
    {
        var files = new[]
        {
            Track("Birdy", "Fire Within", "01 - Wings", Tags("Track 01", "Unknown Album", artist: "Unknown Artist", track: 1)),
            Track("Birdy", "Fire Within", "02 - Heart of Gold", Tags("Track 02", "Unknown Album", artist: "Unknown Artist", track: 2))
        };

        var groups = MusicAlbumGrouper.Group(files);

        groups[0].Evidence.AlbumName.Should().Be("Fire Within");
        groups[0].Evidence.AlbumArtist.Should().Be("Birdy");
        groups[0].Evidence.Tracks.Select(t => t.Title).Should().Equal("Wings", "Heart of Gold");
    }

    [Test]
    public void Group_ShouldFlagDisagreement_WhenTagsAndFolderNameDifferentAlbums()
    {
        var files = new[]
        {
            Track("Birdy", "Fire Within", "01 - Wings", Tags("Wings", "Thriller", "Michael Jackson", track: 1)),
            Track("Birdy", "Fire Within", "02 - Heart of Gold", Tags("Heart of Gold", "Thriller", "Michael Jackson", track: 2))
        };

        var groups = MusicAlbumGrouper.Group(files);

        groups[0].Evidence.TagsAndFolderDisagree.Should().BeTrue();
        groups[0].Evidence.TagAlbum.Should().Be("Thriller");
        groups[0].Evidence.FolderAlbum.Should().Be("Fire Within");
    }

    [Test]
    public void Group_ShouldNotFlagDisagreement_WhenFolderNameContainsTheAlbum()
    {
        var files = new[]
        {
            Track("Downloads", "Birdy - Fire Within (2013) [FLAC]", "01 - Wings", Tags("Wings", "Fire Within", "Birdy", track: 1))
        };

        var groups = MusicAlbumGrouper.Group(files);

        groups[0].Evidence.TagsAndFolderDisagree.Should().BeFalse();
    }

    [Test]
    public void Group_ShouldVoteYear_WhenFilesDisagree()
    {
        var files = new[]
        {
            Track("X", "Album", "01 - A", Tags("A", "Album", "X", track: 1, year: 2013)),
            Track("X", "Album", "02 - B", Tags("B", "Album", "X", track: 2, year: 2013)),
            Track("X", "Album", "03 - C", Tags("C", "Album", "X", track: 3, year: 1999))
        };

        MusicAlbumGrouper.Group(files)[0].Evidence.Year.Should().Be(2013);
    }

    [Test]
    public void Group_ShouldGroupRootFilesByAlbumAndArtist_WhenFilesHaveNoAlbumFolder()
    {
        var files = new[]
        {
            RootTrack("a", Tags("A", "Greatest Hits", "Queen", track: 1)),
            RootTrack("b", Tags("B", "Greatest Hits", "Queen", track: 2)),
            RootTrack("c", Tags("C", "Greatest Hits", "ABBA", track: 1)),
            RootTrack("d")
        };

        var groups = MusicAlbumGrouper.Group(files);

        groups.Should().HaveCount(3);
        groups.Should().OnlyContain(g => !g.Evidence.TagsAndFolderDisagree);
    }

    [Test]
    public void Group_ShouldBeDeterministic_WhenInputOrderChanges()
    {
        var files = new[]
        {
            Track("Mix", "Downloads", "01 - A", Tags("A", "Album One", "X", track: 1)),
            Track("Mix", "Downloads", "02 - B", Tags("B", "Album One", "X", track: 2)),
            Track("Mix", "Downloads", "01 - C", Tags("C", "Album Two", "Y", track: 1)),
            Track("Mix", "Downloads", "02 - D", Tags("D", "Album Two", "Y", track: 2)),
            Track("Birdy", "Fire Within", "01 - Wings", Tags("Wings", "Fire Within", "Birdy", track: 1))
        };

        var forward = MusicAlbumGrouper.Group(files);
        var backward = MusicAlbumGrouper.Group(files.Reverse());

        backward.Select(g => g.Evidence.AlbumName).Should().Equal(forward.Select(g => g.Evidence.AlbumName));
        backward.Select(g => string.Join("|", g.Files.Select(f => f.Path)))
            .Should().Equal(forward.Select(g => string.Join("|", g.Files.Select(f => f.Path))));
    }

    [Test]
    public void ToIdentification_ShouldCarryGroupAlbumIdentity_WhenFileTagsNameAnotherArtist()
    {
        var files = new[]
        {
            Track("Daft Punk", "Random Access Memories", "01 - Give Life Back to Music",
                Tags("Give Life Back to Music", "Random Access Memories", artist: "Daft Punk", track: 1, year: 2013)),
            Track("Daft Punk", "Random Access Memories", "08 - Get Lucky",
                Tags("Get Lucky", "Random Access Memories", artist: "Daft Punk feat. Pharrell Williams", track: 8, year: 2013))
        };
        var group = MusicAlbumGrouper.Group(files).Single();
        var featuring = group.Files.Single(f => f.TrackNumber == 8);

        var identification = featuring.ToIdentification(group.Evidence, "fallback");

        identification.Title.Should().Be("Get Lucky");
        identification.AlbumName.Should().Be("Random Access Memories");
        identification.ArtistName.Should().Be("Daft Punk");
        identification.TrackNumber.Should().Be(8);
        identification.ReleaseYear.Should().Be(new DateOnly(2013, 1, 1));
    }
}
