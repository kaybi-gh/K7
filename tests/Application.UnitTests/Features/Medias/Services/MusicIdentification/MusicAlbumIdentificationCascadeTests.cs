using K7.Server.Application.Features.Medias.Services.MusicIdentification;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Interfaces;
using K7.Server.Domain.Models;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute.ExceptionExtensions;
using static K7.Server.Application.UnitTests.Features.Medias.Services.MusicIdentification.MusicAlbumCandidateScorerTests;

namespace K7.Server.Application.UnitTests.Features.Medias.Services.MusicIdentification;

[TestFixture]
public class MusicAlbumIdentificationCascadeTests
{
    private static readonly (string Title, int Seconds)[] _fireWithin =
    [
        ("Wings", 252),
        ("Heart of Gold", 215),
        ("Light Me Up", 255),
        ("Words as Weapons", 239)
    ];

    private static readonly (string Title, int Seconds)[] _otherTracks =
    [
        ("A Kind of Magic", 264),
        ("Under Pressure", 248),
        ("Radio Ga Ga", 349),
        ("I Want It All", 241)
    ];

    private IMusicAlbumCandidateProvider _provider = null!;

    [SetUp]
    public void SetUp()
    {
        _provider = Substitute.For<IMusicAlbumCandidateProvider>();
        _provider.ProviderName.Returns("musicbrainz");
        _provider.SearchAlbumCandidatesAsync(Arg.Any<MusicAlbumSearchQuery>(), Arg.Any<CancellationToken>())
            .Returns([]);
        _provider.SearchAlbumCandidatesByTrackAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns([]);
        _provider.GetCandidateTracksAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns([]);
    }

    [Test]
    public async Task RunAsync_ShouldStopAtTagSearch_WhenExactSearchIsConfirmedByTracklist()
    {
        var evidence = Tagged("Fire Within", "Birdy");
        _provider.SearchAlbumCandidatesAsync(Arg.Is<MusicAlbumSearchQuery>(q => q.Exact), Arg.Any<CancellationToken>())
            .Returns([Bare("Fire Within", "Birdy", "rg-1", "release-1")]);
        _provider.GetCandidateTracksAsync("release-1", Arg.Any<CancellationToken>())
            .Returns(ToTracks(_fireWithin));

        var outcome = await Run(evidence);

        outcome.Confidence.Should().Be(MusicIdentificationConfidence.High);
        outcome.ReviewReason.Should().BeNull();
        outcome.Best!.Source.Should().Be(MusicIdentificationSource.TagSearch);
        outcome.Best.Candidate.ExternalId.Should().Be("rg-1");
        await _provider.Received(1)
            .SearchAlbumCandidatesAsync(Arg.Any<MusicAlbumSearchQuery>(), Arg.Any<CancellationToken>());
        await _provider.DidNotReceive()
            .SearchAlbumCandidatesByTrackAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task RunAsync_ShouldFallBackToRelaxedSearch_WhenExactSearchFindsNothing()
    {
        var evidence = Tagged("Fire Within (Deluxe Edition)", "Birdy feat. Someone");
        _provider.SearchAlbumCandidatesAsync(
                Arg.Is<MusicAlbumSearchQuery>(q => !q.Exact && q.Album == "Fire Within" && q.Artist == "Birdy"),
                Arg.Any<CancellationToken>())
            .Returns([Bare("Fire Within", "Birdy", "rg-1", "release-1")]);
        _provider.GetCandidateTracksAsync("release-1", Arg.Any<CancellationToken>())
            .Returns(ToTracks(_fireWithin));

        var outcome = await Run(evidence);

        outcome.Confidence.Should().Be(MusicIdentificationConfidence.High);
        outcome.Best!.Source.Should().Be(MusicIdentificationSource.RelaxedSearch);
    }

    [Test]
    public async Task RunAsync_ShouldUseFolderNames_WhenTagsAreMissing()
    {
        var evidence = Local(null, null, _fireWithin) with { FolderAlbum = "Fire Within", FolderArtist = "Birdy" };
        _provider.SearchAlbumCandidatesAsync(
                Arg.Is<MusicAlbumSearchQuery>(q => q.Album == "Fire Within" && q.Artist == "Birdy"),
                Arg.Any<CancellationToken>())
            .Returns([Bare("Fire Within", "Birdy", "rg-1", "release-1")]);
        _provider.GetCandidateTracksAsync("release-1", Arg.Any<CancellationToken>())
            .Returns(ToTracks(_fireWithin));

        var outcome = await Run(evidence);

        outcome.Confidence.Should().Be(MusicIdentificationConfidence.High);
        outcome.Best!.Source.Should().Be(MusicIdentificationSource.FolderSearch);
    }

    [Test]
    public async Task RunAsync_ShouldFindAlbumByTrackTitles_WhenAlbumNameIsUnusable()
    {
        var evidence = Local(null, null, _fireWithin);
        var release = Bare("Fire Within", "Birdy", "rg-1", "release-1");
        var noise = Bare("Best of 2013", "Various Artists", "rg-9", "release-9");
        _provider.SearchAlbumCandidatesByTrackAsync("Words as Weapons", Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns([release, noise]);
        _provider.SearchAlbumCandidatesByTrackAsync("Heart of Gold", Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns([release]);
        _provider.GetCandidateTracksAsync("release-1", Arg.Any<CancellationToken>())
            .Returns(ToTracks(_fireWithin));

        var outcome = await Run(evidence);

        outcome.Confidence.Should().Be(MusicIdentificationConfidence.High);
        outcome.Best!.Source.Should().Be(MusicIdentificationSource.TracklistSearch);
        outcome.Candidates.Should().ContainSingle().Which.ExternalId.Should().Be("rg-1");
    }

    [Test]
    public async Task RunAsync_ShouldReportNoMatch_WhenProviderKnowsNothing()
    {
        var outcome = await Run(Tagged("Fire Within", "Birdy"));

        outcome.Best.Should().BeNull();
        outcome.Confidence.Should().Be(MusicIdentificationConfidence.None);
        outcome.ReviewReason.Should().Be(MusicIdentificationReviewReason.NoMatch);
        outcome.Candidates.Should().BeEmpty();
    }

    [Test]
    public async Task RunAsync_ShouldReportAmbiguousMatch_WhenNamesMatchButTracksDoNot()
    {
        var evidence = Tagged("Greatest Hits", "Queen");
        _provider.SearchAlbumCandidatesAsync(Arg.Any<MusicAlbumSearchQuery>(), Arg.Any<CancellationToken>())
            .Returns([Bare("Greatest Hits", "Queen", "rg-1", "release-1")]);
        _provider.GetCandidateTracksAsync("release-1", Arg.Any<CancellationToken>())
            .Returns(ToTracks(_otherTracks));

        var outcome = await Run(evidence);

        outcome.Confidence.Should().Be(MusicIdentificationConfidence.Low);
        outcome.ReviewReason.Should().Be(MusicIdentificationReviewReason.AmbiguousMatch);
        outcome.Candidates.Should().ContainSingle().Which.ExternalId.Should().Be("rg-1");
    }

    [Test]
    public async Task RunAsync_ShouldStayLow_WhenTracklistCannotBeFetched()
    {
        var evidence = Tagged("Fire Within", "Birdy");
        _provider.SearchAlbumCandidatesAsync(Arg.Any<MusicAlbumSearchQuery>(), Arg.Any<CancellationToken>())
            .Returns([Bare("Fire Within", "Birdy", "rg-1", "release-1")]);

        var outcome = await Run(evidence);

        outcome.Confidence.Should().Be(MusicIdentificationConfidence.Low);
        outcome.ReviewReason.Should().Be(MusicIdentificationReviewReason.AmbiguousMatch);
    }

    [Test]
    public async Task RunAsync_ShouldStayLow_WhenSameNamedReleasesAreNotAllChecked()
    {
        // "Greatest Hits" by the right artist: a dozen releases, a few checked and refuted. The
        // unchecked ones must not come out as a plausible match.
        var evidence = Tagged("Greatest Hits", "Queen");
        var many = Enumerable.Range(1, 12)
            .Select(i => Bare("Greatest Hits", "Queen", $"rg-{i:00}", $"release-{i:00}") with { TrackCount = 4 })
            .ToList();
        _provider.SearchAlbumCandidatesAsync(Arg.Any<MusicAlbumSearchQuery>(), Arg.Any<CancellationToken>())
            .Returns(many);
        _provider.GetCandidateTracksAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(ToTracks(_otherTracks));

        var outcome = await Run(evidence);

        outcome.Confidence.Should().Be(MusicIdentificationConfidence.Low);
        outcome.ReviewReason.Should().Be(MusicIdentificationReviewReason.AmbiguousMatch);
    }

    [Test]
    public async Task RunAsync_ShouldReportDisagreement_WhenTagsAndFolderNameDifferentAlbums()
    {
        var evidence = Tagged("Thriller", "Birdy") with
        {
            FolderAlbum = "Fire Within",
            FolderArtist = "Birdy",
            TagsAndFolderDisagree = true
        };
        _provider.SearchAlbumCandidatesAsync(Arg.Any<MusicAlbumSearchQuery>(), Arg.Any<CancellationToken>())
            .Returns([Bare("Thriller", "Michael Jackson", "rg-2", "release-2")]);
        _provider.GetCandidateTracksAsync("release-2", Arg.Any<CancellationToken>())
            .Returns(ToTracks(_otherTracks));

        var outcome = await Run(evidence);

        outcome.Confidence.Should().NotBe(MusicIdentificationConfidence.High);
        outcome.ReviewReason.Should().Be(MusicIdentificationReviewReason.TagsAndFolderDisagree);
    }

    [Test]
    public async Task RunAsync_ShouldPreferTheReleaseWhoseTracksMatch_WhenSeveralShareTheName()
    {
        var evidence = Tagged("Greatest Hits", "Queen", _otherTracks);
        _provider.SearchAlbumCandidatesAsync(Arg.Any<MusicAlbumSearchQuery>(), Arg.Any<CancellationToken>())
            .Returns(
            [
                Bare("Greatest Hits", "Queen", "rg-a", "release-a"),
                Bare("Greatest Hits", "Queen", "rg-b", "release-b")
            ]);
        _provider.GetCandidateTracksAsync("release-a", Arg.Any<CancellationToken>())
            .Returns(ToTracks(_fireWithin));
        _provider.GetCandidateTracksAsync("release-b", Arg.Any<CancellationToken>())
            .Returns(ToTracks(_otherTracks));

        var outcome = await Run(evidence);

        outcome.Best!.Candidate.ExternalId.Should().Be("rg-b");
        outcome.Confidence.Should().Be(MusicIdentificationConfidence.High);
        outcome.Candidates.Select(c => c.ExternalId).Should().Equal("rg-b", "rg-a");
    }

    [Test]
    public async Task RunAsync_ShouldNotSendTheSameQueryTwice_WhenStepsOverlap()
    {
        var evidence = Local("Fire Within", "Birdy", _fireWithin) with { FolderAlbum = "Fire Within", FolderArtist = "Birdy" };

        await Run(evidence);

        await _provider.Received(1).SearchAlbumCandidatesAsync(
            Arg.Is<MusicAlbumSearchQuery>(q => !q.Exact && q.Album == "Fire Within" && q.Artist == "Birdy"),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task RunAsync_ShouldCapTracklistFetches_WhenManyCandidatesComeBack()
    {
        var evidence = Tagged("Greatest Hits", "Queen");
        var many = Enumerable.Range(1, 12)
            .Select(i => Bare("Greatest Hits", "Queen", $"rg-{i:00}", $"release-{i:00}"))
            .ToList();
        _provider.SearchAlbumCandidatesAsync(Arg.Any<MusicAlbumSearchQuery>(), Arg.Any<CancellationToken>())
            .Returns(many);
        _provider.GetCandidateTracksAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(ToTracks(_otherTracks));

        await Run(evidence);

        await _provider.Received(2).GetCandidateTracksAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task RunAsync_ShouldKeepGoing_WhenAProviderCallFails()
    {
        var evidence = Tagged("Fire Within", "Birdy");
        _provider.SearchAlbumCandidatesAsync(Arg.Is<MusicAlbumSearchQuery>(q => q.Exact), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("503"));
        _provider.SearchAlbumCandidatesAsync(Arg.Is<MusicAlbumSearchQuery>(q => !q.Exact), Arg.Any<CancellationToken>())
            .Returns([Bare("Fire Within", "Birdy", "rg-1", "release-1")]);
        _provider.GetCandidateTracksAsync("release-1", Arg.Any<CancellationToken>())
            .Returns(ToTracks(_fireWithin));

        var outcome = await Run(evidence);

        outcome.Confidence.Should().Be(MusicIdentificationConfidence.High);
        outcome.Best!.Source.Should().Be(MusicIdentificationSource.RelaxedSearch);
    }

    [Test]
    public async Task RunAsync_ShouldPropagateCancellation_WhenTokenIsCancelled()
    {
        _provider.SearchAlbumCandidatesAsync(Arg.Any<MusicAlbumSearchQuery>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new OperationCanceledException());

        var act = () => Run(Tagged("Fire Within", "Birdy"));

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Test]
    public void Plan_ShouldOrderSearchesFromTagsToFolder_WhenBothAreKnown()
    {
        var evidence = Tagged("Fire Within (Deluxe)", "Birdy feat. Someone") with
        {
            FolderAlbum = "Birdy - 2013 - Fire Within"
        };

        var plan = MusicAlbumSearchPlanner.Plan(evidence);

        plan.Select(p => p.Source).Should().Equal(
            MusicIdentificationSource.TagSearch,
            MusicIdentificationSource.RelaxedSearch,
            MusicIdentificationSource.RelaxedSearch,
            MusicIdentificationSource.FolderSearch,
            MusicIdentificationSource.FolderSearch);
        plan[0].Query.Should().BeEquivalentTo(new MusicAlbumSearchQuery
        {
            Album = "Fire Within (Deluxe)",
            Artist = "Birdy feat. Someone",
            Exact = true
        });
        plan[1].Query.Album.Should().Be("Fire Within");
        plan[1].Query.Artist.Should().Be("Birdy");
        plan[2].Query.Artist.Should().BeNull();
        plan[4].Query.Album.Should().Be("Fire Within");
        plan[4].Query.Artist.Should().Be("Birdy");
    }

    [Test]
    public void Plan_ShouldBeEmpty_WhenNoNameIsKnown()
    {
        MusicAlbumSearchPlanner.Plan(Local(null, null, _fireWithin)).Should().BeEmpty();
    }

    [TestCase("Birdy - Fire Within", "Birdy", "Fire Within")]
    [TestCase("Birdy - 2013 - Fire Within", "Birdy", "Fire Within")]
    [TestCase("Artist - Album - Part Two", "Artist", "Album - Part Two")]
    public void SplitArtistAndAlbum_ShouldSplit_WhenFolderUsesDashLayout(string folder, string artist, string album)
    {
        MusicAlbumSearchPlanner.SplitArtistAndAlbum(folder).Should().Be((artist, album));
    }

    [TestCase("Fire Within")]
    [TestCase("Birdy - 2013")]
    public void SplitArtistAndAlbum_ShouldReturnNull_WhenThereIsNoAlbumPart(string folder)
    {
        MusicAlbumSearchPlanner.SplitArtistAndAlbum(folder).Should().BeNull();
    }

    private Task<MusicAlbumCascadeOutcome> Run(MusicAlbumLocalEvidence evidence) =>
        new MusicAlbumIdentificationCascade(_provider, NullLogger.Instance).RunAsync(evidence);

    private static MusicAlbumLocalEvidence Tagged(
        string album,
        string artist,
        IReadOnlyList<(string Title, int Seconds)>? tracks = null) =>
        Local(album, artist, tracks ?? _fireWithin) with { TagAlbum = album, TagAlbumArtist = artist };

    /// <summary>A search hit: names only, the tracklist comes from a second request.</summary>
    private static MusicAlbumCandidate Bare(string title, string artist, string externalId, string releaseId) =>
        Candidate(title, artist, [], externalId, releaseId) with { Tracks = null, TrackCount = null };
}
