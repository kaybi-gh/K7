using K7.Server.Application.Common;
using K7.Server.Application.Features.Medias.Services;
using K7.Server.Application.Features.Medias.Services.MusicIdentification;
using K7.Server.Domain.Entities.Metadatas.External;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Interfaces;
using K7.Server.Domain.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using static K7.Server.Application.UnitTests.Features.Medias.Services.MusicIdentification.MusicAlbumCandidateScorerTests;

namespace K7.Server.Application.UnitTests.Features.Medias.Services;

[TestFixture]
public class MusicMetadataIdentityServiceEvidenceTests
{
    private static readonly (string Title, int Seconds)[] _tracks =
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

    private IMetadataProvider<ExternalMusicAlbumMetadata> _legacyProvider = null!;
    private IMusicAlbumCandidateProvider _candidateProvider = null!;
    private ServiceProvider? _services;

    [SetUp]
    public void SetUp()
    {
        _legacyProvider = Substitute.For<IMetadataProvider<ExternalMusicAlbumMetadata>>();
        _legacyProvider.SearchAsync(
                Arg.Any<MediaIdentification>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns("rg-legacy");

        _candidateProvider = Substitute.For<IMusicAlbumCandidateProvider>();
        _candidateProvider.ProviderName.Returns("musicbrainz");
        _candidateProvider.SearchAlbumCandidatesAsync(Arg.Any<MusicAlbumSearchQuery>(), Arg.Any<CancellationToken>())
            .Returns([]);
        _candidateProvider
            .SearchAlbumCandidatesByTrackAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns([]);
        _candidateProvider.GetCandidateTracksAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns([]);
    }

    [TearDown]
    public void TearDown() => _services?.Dispose();

    [Test]
    public async Task ResolveAlbumAsync_ShouldTrustEmbeddedIds_WithoutSearching()
    {
        var sut = CreateSut(withCandidateProvider: true);
        var identification = new MediaIdentification("Fire Within")
        {
            AlbumName = "Fire Within",
            MusicBrainzReleaseGroupId = "rg-tags",
            MusicBrainzReleaseId = "release-tags",
            MusicBrainzAlbumArtistId = "artist-tags"
        };

        var resolution = await sut.ResolveAlbumAsync(Evidence(), identification, "musicbrainz", "en", "en");

        resolution.Match.Should().Be(new MusicAlbumIdentityMatch("musicbrainz", "rg-tags", "artist-tags", "release-tags"));
        resolution.Confidence.Should().Be(MusicIdentificationConfidence.High);
        resolution.Source.Should().Be(MusicIdentificationSource.EmbeddedId);
        resolution.ReviewReason.Should().BeNull();
        await _candidateProvider.DidNotReceiveWithAnyArgs().SearchAlbumCandidatesAsync(default!, default);
    }

    [Test]
    public async Task ResolveAlbumAsync_ShouldKeepLegacySearch_WhenProviderCannotListCandidates()
    {
        var sut = CreateSut(withCandidateProvider: false);

        var resolution = await sut.ResolveAlbumAsync(Evidence(), Identification(), "musicbrainz", "en", "en");

        resolution.Match!.ExternalId.Should().Be("rg-legacy");
        resolution.Confidence.Should().BeNull();
        resolution.Source.Should().Be(MusicIdentificationSource.TagSearch);
    }

    [Test]
    public async Task ResolveAlbumAsync_ShouldReturnFullMatch_WhenCandidateIsConfirmedByTracks()
    {
        var sut = CreateSut(withCandidateProvider: true);
        ReturnCandidate(_tracks);

        var resolution = await sut.ResolveAlbumAsync(Evidence(), Identification(), MetadataProviderNames.Auto, "en", "en");

        resolution.Match.Should().Be(new MusicAlbumIdentityMatch("musicbrainz", "rg-1", "artist-1", "release-1"));
        resolution.Confidence.Should().Be(MusicIdentificationConfidence.High);
        resolution.Source.Should().Be(MusicIdentificationSource.TagSearch);
        resolution.Score.Should().BeGreaterThan(0.8);
        resolution.ReviewReason.Should().BeNull();
        await _legacyProvider.DidNotReceiveWithAnyArgs().SearchAsync(default!, default, default, default);
    }

    [Test]
    public async Task ResolveAlbumAsync_ShouldLeaveEditionOpen_WhenCandidateEditionHasMoreTracksThanTheFiles()
    {
        // The search returned the deluxe edition: the album is right, the edition is not.
        var sut = CreateSut(withCandidateProvider: true);
        ReturnCandidate([.. _tracks, ("Bonus One", 200), ("Bonus Two", 210)]);

        var resolution = await sut.ResolveAlbumAsync(Evidence(), Identification(), "musicbrainz", "en", "en");

        resolution.Match!.ExternalId.Should().Be("rg-1");
        resolution.Match.PreferredReleaseId.Should().BeNull();
    }

    [Test]
    public async Task ResolveAlbumAsync_ShouldWithholdArtistId_WhenMatchIsOnlyPlausible()
    {
        var sut = CreateSut(withCandidateProvider: true);
        ReturnCandidate([_tracks[0], _tracks[1], ("Something Else", 100), ("Another One", 90)]);

        var resolution = await sut.ResolveAlbumAsync(Evidence(), Identification(), "musicbrainz", "en", "en");

        resolution.Confidence.Should().Be(MusicIdentificationConfidence.Medium);
        resolution.Match!.ExternalId.Should().Be("rg-1");
        resolution.Match.ArtistMusicBrainzId.Should().BeNull();
        resolution.ReviewReason.Should().Be(MusicIdentificationReviewReason.UnconfirmedMatch);
        resolution.Candidates.Should().ContainSingle();
    }

    [Test]
    public async Task ResolveAlbumAsync_ShouldReturnNoMatchButKeepCandidates_WhenTracksContradictTheNames()
    {
        var sut = CreateSut(withCandidateProvider: true);
        ReturnCandidate(_otherTracks);

        var resolution = await sut.ResolveAlbumAsync(Evidence(), Identification(), "musicbrainz", "en", "en");

        resolution.Match.Should().BeNull();
        resolution.Confidence.Should().Be(MusicIdentificationConfidence.Low);
        resolution.Source.Should().Be(MusicIdentificationSource.None);
        resolution.ReviewReason.Should().Be(MusicIdentificationReviewReason.AmbiguousMatch);
        resolution.Candidates.Should().ContainSingle().Which.ExternalId.Should().Be("rg-1");
    }

    [Test]
    public async Task ResolveAlbumAsync_ShouldReportNoMatch_WhenProviderKnowsNothing()
    {
        var sut = CreateSut(withCandidateProvider: true);

        var resolution = await sut.ResolveAlbumAsync(Evidence(), Identification(), "musicbrainz", "en", "en");

        resolution.Match.Should().BeNull();
        resolution.Confidence.Should().Be(MusicIdentificationConfidence.None);
        resolution.ReviewReason.Should().Be(MusicIdentificationReviewReason.NoMatch);
    }

    private void ReturnCandidate(IReadOnlyList<(string Title, int Seconds)>? tracks)
    {
        var candidate = Candidate("Fire Within", "Birdy", []) with
        {
            Tracks = null,
            TrackCount = null,
            ArtistExternalId = "artist-1"
        };
        _candidateProvider.SearchAlbumCandidatesAsync(Arg.Any<MusicAlbumSearchQuery>(), Arg.Any<CancellationToken>())
            .Returns([candidate]);
        if (tracks is not null)
        {
            _candidateProvider.GetCandidateTracksAsync("release-1", Arg.Any<CancellationToken>())
                .Returns(ToTracks(tracks));
        }
    }

    private MusicMetadataIdentityService CreateSut(bool withCandidateProvider)
    {
        var services = new ServiceCollection();
        services.AddKeyedSingleton("musicbrainz", _legacyProvider);
        if (withCandidateProvider)
            services.AddKeyedSingleton("musicbrainz", _candidateProvider);
        _services = services.BuildServiceProvider();

        return new MusicMetadataIdentityService(
            _services,
            Substitute.For<ILogger<MusicMetadataIdentityService>>());
    }

    private static MusicAlbumLocalEvidence Evidence() =>
        Local("Fire Within", "Birdy", _tracks) with { TagAlbum = "Fire Within", TagAlbumArtist = "Birdy" };

    private static MediaIdentification Identification() =>
        new("Fire Within") { AlbumName = "Fire Within", ArtistName = "Birdy" };
}
