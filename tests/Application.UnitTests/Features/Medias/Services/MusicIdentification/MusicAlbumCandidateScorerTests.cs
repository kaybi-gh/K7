using K7.Server.Application.Features.Medias.Services.MusicIdentification;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Models;

namespace K7.Server.Application.UnitTests.Features.Medias.Services.MusicIdentification;

[TestFixture]
public class MusicAlbumCandidateScorerTests
{
    private static readonly (string Title, int Seconds)[] _fireWithin =
    [
        ("Wings", 252),
        ("Heart of Gold", 215),
        ("Light Me Up", 255),
        ("Words as Weapons", 239)
    ];

    [Test]
    public void Score_ShouldBeHigh_WhenNamesTracksAndDurationsMatch()
    {
        var local = Local("Fire Within", "Birdy", _fireWithin);
        var candidate = Candidate("Fire Within", "Birdy", _fireWithin);

        var score = MusicAlbumCandidateScorer.Score(local, candidate);

        score.Total.Should().BeApproximately(1, 0.001);
        MusicAlbumCandidateScorer.Classify(score).Should().Be(MusicIdentificationConfidence.High);
    }

    [Test]
    public void Score_ShouldStayHigh_WhenLocalNamesCarryEditionAndFeaturing()
    {
        var local = Local("Fire Within (Deluxe Edition)", "Birdy feat. Someone", _fireWithin);
        var candidate = Candidate("Fire Within", "Birdy", _fireWithin);

        var score = MusicAlbumCandidateScorer.Score(local, candidate);

        MusicAlbumCandidateScorer.Classify(score).Should().Be(MusicIdentificationConfidence.High);
    }

    [Test]
    public void Score_ShouldNotBeHigh_WhenAlbumAndArtistMatchButTracksDoNot()
    {
        var local = Local("Greatest Hits", "Queen", [("Bohemian Rhapsody", 355), ("Killer Queen", 180), ("Somebody to Love", 296)]);
        var candidate = Candidate("Greatest Hits", "Queen", [("A Kind of Magic", 264), ("Under Pressure", 248), ("Radio Ga Ga", 349)]);

        var score = MusicAlbumCandidateScorer.Score(local, candidate);

        score.AlbumTitle.Should().Be(1);
        score.Artist.Should().Be(1);
        MusicAlbumCandidateScorer.Classify(score).Should().Be(MusicIdentificationConfidence.Low);
    }

    [Test]
    public void Score_ShouldBeHigh_WhenTitlesAreUnusableButDurationsLineUp()
    {
        var local = Local("Fire Within", "Birdy", _fireWithin, withTitles: false);
        var candidate = Candidate("Fire Within", "Birdy", _fireWithin);

        var score = MusicAlbumCandidateScorer.Score(local, candidate);

        score.Tracks.Should().BeApproximately(0.85, 0.001);
        MusicAlbumCandidateScorer.Classify(score).Should().Be(MusicIdentificationConfidence.High);
    }

    [Test]
    public void Score_ShouldFindTracksByTitle_WhenLocalNumberingIsWrong()
    {
        var shuffled = new[] { _fireWithin[2], _fireWithin[0], _fireWithin[3], _fireWithin[1] };
        var local = Local("Fire Within", "Birdy", shuffled);
        var candidate = Candidate("Fire Within", "Birdy", _fireWithin);

        var score = MusicAlbumCandidateScorer.Score(local, candidate);

        score.Tracks.Should().BeApproximately(0.9, 0.001);
        MusicAlbumCandidateScorer.Classify(score).Should().Be(MusicIdentificationConfidence.High);
    }

    [Test]
    public void Score_ShouldStayHigh_WhenLocalFolderHoldsOnlyPartOfTheRelease()
    {
        var local = Local("Fire Within", "Birdy", _fireWithin.Take(2).ToArray());
        var candidate = Candidate("Fire Within", "Birdy", _fireWithin);

        var score = MusicAlbumCandidateScorer.Score(local, candidate);

        score.TrackCount.Should().Be(0.75);
        MusicAlbumCandidateScorer.Classify(score).Should().Be(MusicIdentificationConfidence.High);
    }

    [Test]
    public void Score_ShouldPenalizeExtraLocalFilesMoreThanMissingOnes_WhenTrackCountsDiffer()
    {
        // 2 files of a 4-track release: an incomplete copy. 4 files for a 2-track release: that
        // release cannot hold them.
        var partialCopy = MusicAlbumCandidateScorer.Score(
            Local("Fire Within", "Birdy", _fireWithin.Take(2).ToArray()),
            Candidate("Fire Within", "Birdy", _fireWithin));
        var tooManyFiles = MusicAlbumCandidateScorer.Score(
            Local("Fire Within", "Birdy", _fireWithin),
            Candidate("Fire Within", "Birdy", _fireWithin.Take(2).ToArray()));

        partialCopy.TrackCount.Should().Be(0.75);
        tooManyFiles.TrackCount.Should().Be(0);
    }

    [Test]
    public void Score_ShouldPreferTheEditionThatHoldsEveryFile_WhenTwoEditionsShareTheSameTracks()
    {
        var local = Local("Fire Within", "Birdy", _fireWithin);
        var shortEdition = Candidate("Fire Within", "Birdy", _fireWithin.Take(3).ToArray());
        var fullEdition = Candidate("Fire Within", "Birdy", _fireWithin);

        MusicAlbumCandidateScorer.Score(local, fullEdition).Total
            .Should().BeGreaterThan(MusicAlbumCandidateScorer.Score(local, shortEdition).Total);
    }

    [Test]
    public void Score_ShouldLeaveOutArtist_WhenLocalArtistIsUnknown()
    {
        var local = Local("Fire Within", null, _fireWithin);
        var candidate = Candidate("Fire Within", "Birdy", _fireWithin);

        var score = MusicAlbumCandidateScorer.Score(local, candidate);

        score.Artist.Should().BeNull();
        score.Total.Should().BeApproximately(1, 0.001);
    }

    [Test]
    public void Score_ShouldGiveFullArtistScore_WhenProviderArtistIdMatches()
    {
        var local = Local("Fire Within", "A Different Spelling", _fireWithin) with { MusicBrainzAlbumArtistId = "artist-1" };
        var candidate = Candidate("Fire Within", "Birdy", _fireWithin) with { ArtistExternalId = "ARTIST-1" };

        MusicAlbumCandidateScorer.Score(local, candidate).Artist.Should().Be(1);
    }

    [Test]
    public void Score_ShouldUseFolderName_WhenItMatchesBetterThanTheTag()
    {
        var local = Local("Thriller", "Birdy", _fireWithin) with { TagAlbum = "Thriller", FolderAlbum = "Fire Within" };
        var candidate = Candidate("Fire Within", "Birdy", _fireWithin);

        MusicAlbumCandidateScorer.Score(local, candidate).AlbumTitle.Should().Be(1);
    }

    [Test]
    public void Classify_ShouldBeLow_WhenTracklistWasNotFetched()
    {
        var local = Local("Fire Within", "Birdy", _fireWithin);
        var candidate = Candidate("Fire Within", "Birdy", _fireWithin) with { Tracks = null, TrackCount = 4 };

        var score = MusicAlbumCandidateScorer.Score(local, candidate);

        score.Tracks.Should().BeNull();
        score.Total.Should().BeLessThan(MusicAlbumCandidateScorer.MediumThreshold);
        MusicAlbumCandidateScorer.Classify(score).Should().Be(MusicIdentificationConfidence.Low);
    }

    [Test]
    public void Score_ShouldRankUncheckedCandidateBelowConfirmedOne_WhenNamesAreIdentical()
    {
        var local = Local("Fire Within", "Birdy", _fireWithin);
        var confirmed = Candidate("Fire Within", "Birdy", _fireWithin);
        var notChecked = confirmed with { Tracks = null };

        MusicAlbumCandidateScorer.Score(local, notChecked).Total
            .Should().BeLessThan(MusicAlbumCandidateScorer.Score(local, confirmed).Total);
    }

    [Test]
    public void Score_ShouldBeHigh_WhenFilesAreOnlyNumberedPlaceholders()
    {
        // "Track 01.flac" without tags: no title, a position and a duration.
        var local = Local("Moon Safari", "Air", _fireWithin, withTitles: false);
        var candidate = Candidate("Moon Safari", "Air", _fireWithin);

        MusicAlbumCandidateScorer.Classify(MusicAlbumCandidateScorer.Score(local, candidate))
            .Should().Be(MusicIdentificationConfidence.High);
    }

    [Test]
    public void Classify_ShouldBeMedium_WhenTracksOnlyPartlyMatch()
    {
        var local = Local("Fire Within", "Birdy", _fireWithin);
        var candidate = Candidate(
            "Fire Within",
            "Birdy",
            [_fireWithin[0], _fireWithin[1], ("Something Else", 100), ("Another One", 90)]);

        var score = MusicAlbumCandidateScorer.Score(local, candidate);

        score.Tracks.Should().BeInRange(MusicAlbumCandidateScorer.MediumMinimumTracks, MusicAlbumCandidateScorer.HighMinimumTracks);
        MusicAlbumCandidateScorer.Classify(score).Should().Be(MusicIdentificationConfidence.Medium);
    }

    [Test]
    public void Classify_ShouldBeLow_WhenNothingMatches()
    {
        var local = Local("Fire Within", "Birdy", _fireWithin);
        var candidate = Candidate("Thriller", "Michael Jackson", [("Billie Jean", 294), ("Beat It", 258)]);

        MusicAlbumCandidateScorer.Classify(MusicAlbumCandidateScorer.Score(local, candidate))
            .Should().Be(MusicIdentificationConfidence.Low);
    }

    internal static MusicAlbumLocalEvidence Local(
        string? album,
        string? artist,
        IReadOnlyList<(string Title, int Seconds)> tracks,
        bool withTitles = true) =>
        new()
        {
            AlbumName = album,
            AlbumArtist = artist,
            Tracks = tracks
                .Select((t, i) => new MusicLocalTrack(
                    withTitles ? t.Title : null, 1, i + 1, TimeSpan.FromSeconds(t.Seconds), $"/music/{i + 1:00}.flac"))
                .ToList()
        };

    internal static MusicAlbumCandidate Candidate(
        string title,
        string artist,
        IReadOnlyList<(string Title, int Seconds)> tracks,
        string externalId = "rg-1",
        string? releaseId = "release-1") =>
        new()
        {
            ExternalId = externalId,
            ReleaseId = releaseId,
            Title = title,
            ArtistName = artist,
            TrackCount = tracks.Count,
            Tracks = ToTracks(tracks)
        };

    internal static IReadOnlyList<MusicAlbumCandidateTrack> ToTracks(IReadOnlyList<(string Title, int Seconds)> tracks) =>
        tracks
            .Select((t, i) => new MusicAlbumCandidateTrack
            {
                Title = t.Title,
                DiscNumber = 1,
                TrackNumber = i + 1,
                Duration = TimeSpan.FromSeconds(t.Seconds)
            })
            .ToList();
}
