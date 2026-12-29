using K7.Server.Application.Common.Configuration;
using K7.Server.Application.Common.Models;
using K7.Server.Application.Features.Diagnostics.Commands.IgnoreDiagnosticItems;
using K7.Server.Application.Features.Diagnostics.Queries.GetDiagnosticItems;
using K7.Server.Application.Features.Diagnostics.Queries.GetDiagnosticsState;
using K7.Server.Application.Features.Diagnostics.Queries.GetDiagnosticsSummary;
using K7.Server.Application.Features.Diagnostics.Queries.GetDuplicateGroups;
using K7.Server.Application.Features.Diagnostics.Services;
using K7.Server.Application.Features.Medias.Services.MusicIdentification;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Federation;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Models;
using K7.Server.Infrastructure.Database.Context.Data;
using K7.Shared.Dtos.Diagnostics;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace K7.Server.Application.UnitTests.Features.Diagnostics.Queries;

[TestFixture]
public class GetDiagnosticItemsPagingTests
{
    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private GetDiagnosticItemsQueryHandler _handler = null!;
    private Guid _libraryId;
    private Guid _libraryGroupId;

    [SetUp]
    public void SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new ApplicationDbContext(options);
        _context.Database.EnsureCreated();
        _handler = new GetDiagnosticItemsQueryHandler(_context, Options.Create(new PathsConfiguration()));
        SeedLibrary();
    }

    [TearDown]
    public void TearDown()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    [Test]
    public async Task Handle_ShouldKeepTheNamesThatContainTheText_WhenSearching()
    {
        AddMovie("Blue River", 2020);
        AddMovie("Red Lake", 2020);
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(
            new GetDiagnosticItemsQuery
            {
                Issues = [DiagnosticIssue.MissingExternalId],
                Search = " river ",
                PageNumber = 1,
                PageSize = 10
            },
            CancellationToken.None);

        result.TotalCount.Should().Be(1);
        result.Items.Should().ContainSingle(i => i.EntityName.Contains("Blue River"));
    }

    [Test]
    public async Task State_ShouldCountEachTitleOnceUnderItsWorstIssue()
    {
        AddMovie("No id and no poster", 2020);
        var noPoster = AddMovie("No poster", 2020);
        AddExternalId(noPoster, "tmdb", "1");
        await _context.SaveChangesAsync();
        var rows = await _handler.Handle(
            new GetDiagnosticItemsQuery { PageNumber = 1, PageSize = 50 }, CancellationToken.None);

        var state = await new GetDiagnosticsStateQueryHandler(_context, Options.Create(new PathsConfiguration()))
            .Handle(new GetDiagnosticsStateQuery { LibraryId = _libraryId }, CancellationToken.None);

        state.BlockedCount.Should().Be(rows.Items.Count(i => i.Severity == DiagnosticSeverity.Error));
        state.ToCheckCount.Should().Be(rows.Items.Count(i => i.Severity == DiagnosticSeverity.Warning));
        state.ToCompleteCount.Should().Be(rows.Items.Count(i => i.Severity == DiagnosticSeverity.Info));
        (state.HealthyCount + state.BlockedCount + state.ToCheckCount + state.ToCompleteCount).Should().Be(2);
    }

    [Test]
    public async Task Duplicates_ShouldGroupTheEntriesThatShareAnId()
    {
        var first = AddMovie("Twin", 2020);
        var second = AddMovie("Twin again", 2021);
        AddMovie("Alone", 2020);
        AddExternalId(first, "tmdb", "7");
        AddExternalId(second, "tmdb", "7");
        await _context.SaveChangesAsync();

        var result = await new GetDuplicateGroupsQueryHandler(_context)
            .Handle(new GetDuplicateGroupsQuery { LibraryId = _libraryId }, CancellationToken.None);

        result.TotalCount.Should().Be(1);
        result.Groups.Should().ContainSingle().Which.Entries.Select(e => e.Id).Should().BeEquivalentTo([first, second]);
        result.Groups[0].CanMerge.Should().BeTrue();
        result.Groups[0].Entries.Should().OnlyContain(e => e.Url != null && e.ContentCount == null);
    }

    [Test]
    public async Task Handle_ShouldReturnMissingExternalIdPage_WhenOtherIssuesSortFirst()
    {
        // Movies with external ids but no posters sort first ("Alpha...") and would fill page 1
        // of the broad candidate query, hiding MissingExternalId medias ("Zulu...") after filter.
        for (var i = 0; i < 30; i++)
        {
            var id = AddMovie($"Alpha {i:D2}", 2020);
            AddExternalId(id, "tmdb", $"{1000 + i}");
        }

        var missing1 = AddMovie("Zulu Missing 1", 2020);
        var missing2 = AddMovie("Zulu Missing 2", 2020);
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(
            new GetDiagnosticItemsQuery
            {
                EntityType = DiagnosticEntityType.Media,
                Issues = [DiagnosticIssue.MissingExternalId],
                PageNumber = 1,
                PageSize = 10
            },
            CancellationToken.None);

        result.TotalCount.Should().Be(2);
        result.Items.Should().HaveCount(2);
        result.Items.Select(i => i.EntityId).Should().BeEquivalentTo([missing1, missing2]);
        result.Items.Should().OnlyContain(i =>
            i.Issues.Count == 1 && i.Issues[0] == DiagnosticIssue.MissingExternalId);
    }

    [Test]
    public async Task Handle_ShouldRespectLibraryFilter_ForMissingExternalId()
    {
        var otherLibraryId = Guid.NewGuid();
        _context.Libraries.Add(new Library
        {
            Id = otherLibraryId,
            LibraryGroupId = _libraryGroupId,
            Title = "Other",
            MediaType = LibraryMediaType.Movie,
            RootPath = "/other",
            MetadataProviderName = "tmdb",
            MetadataLanguage = "fr",
            MetadataFallbackLanguage = "en"
        });

        var inLibrary = AddMovie("Local Missing", 2020);
        var elsewhere = AddMovie("Elsewhere Missing", 2020, libraryId: otherLibraryId);
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(
            new GetDiagnosticItemsQuery
            {
                LibraryId = _libraryId,
                Issues = [DiagnosticIssue.MissingExternalId],
                PageNumber = 1,
                PageSize = 20
            },
            CancellationToken.None);

        result.TotalCount.Should().Be(1);
        result.Items.Should().ContainSingle(i => i.EntityId == inLibrary);
        result.Items.Should().NotContain(i => i.EntityId == elsewhere);
    }

    [Test]
    public async Task Handle_ShouldKeepMultipleIssuesOnSameMediaRow()
    {
        // Each movie lacks pictures AND external ids => one row with both issues.
        AddMovie("Alpha Multi", 2020);
        AddMovie("Bravo Multi", 2020);
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(
            new GetDiagnosticItemsQuery
            {
                EntityType = DiagnosticEntityType.Media,
                PageNumber = 1,
                PageSize = 50
            },
            CancellationToken.None);

        result.TotalCount.Should().Be(2);
        result.Items.Should().HaveCount(2);
        result.Items.Should().OnlyContain(i =>
            i.Issues.Contains(DiagnosticIssue.MissingExternalId)
            && i.Issues.Contains(DiagnosticIssue.MissingPictures));
    }

    [Test]
    public async Task Handle_ShouldIncludeMusicTracksMissingAudioAnalysis_WhenLinkedOnlyViaIndexedFile()
    {
        // Tracks are typically linked through IndexedFiles, not MediaLibraryAvailability.
        // Summary counts them that way; the items query must too or the UI shows e.g. 3 albums vs 63 items.
        var musicGroupId = Guid.NewGuid();
        var musicLibraryId = Guid.NewGuid();
        _context.LibraryGroups.Add(new LibraryGroup
        {
            Id = musicGroupId,
            Title = "Music",
            MediaType = LibraryMediaType.Music
        });
        _context.Libraries.Add(new Library
        {
            Id = musicLibraryId,
            LibraryGroupId = musicGroupId,
            Title = "Music",
            MediaType = LibraryMediaType.Music,
            RootPath = "/music",
            MetadataProviderName = "musicbrainz",
            MetadataLanguage = "fr",
            MetadataFallbackLanguage = "en",
            MusicAudioAnalysisEnabled = true
        });

        var albumId = Guid.NewGuid();
        _context.Medias.Add(new MusicAlbum { Id = albumId, Title = "Only Album" });
        _context.MediaLibraryAvailabilities.Add(new MediaLibraryAvailability
        {
            LibraryId = musicLibraryId,
            MediaId = albumId
        });

        var trackIds = new List<Guid>();
        for (var i = 1; i <= 5; i++)
        {
            var trackId = Guid.NewGuid();
            trackIds.Add(trackId);
            _context.Medias.Add(new MusicTrack
            {
                Id = trackId,
                Title = $"Track {i}",
                AlbumId = albumId,
                TrackNumber = i
            });
            _context.IndexedFiles.Add(new IndexedFile
            {
                Id = Guid.NewGuid(),
                LibraryId = musicLibraryId,
                Name = $"track{i}",
                Extension = ".flac",
                Path = $"/music/album/track{i}.flac",
                Hash = (uint)i,
                Size = 1000,
                MediaId = trackId
            });
        }

        await _context.SaveChangesAsync();

        var result = await _handler.Handle(
            new GetDiagnosticItemsQuery
            {
                LibraryId = musicLibraryId,
                EntityType = DiagnosticEntityType.Media,
                Issues = [DiagnosticIssue.MissingAudioAnalysis],
                PageNumber = 1,
                PageSize = 50
            },
            CancellationToken.None);

        result.TotalCount.Should().Be(5);
        result.Items.Should().HaveCount(5);
        result.Items.Select(i => i.EntityId).Should().BeEquivalentTo(trackIds);
        result.Items.Should().OnlyContain(i =>
            i.Issues.Count == 1 && i.Issues[0] == DiagnosticIssue.MissingAudioAnalysis);
    }

    [Test]
    public async Task Handle_ShouldReturnMergedOrphanFileRows_WhenFilteringOrphanOrUnidentified()
    {
        var identifiedOrphanId = Guid.NewGuid();
        var unidentifiedOrphanId = Guid.NewGuid();
        var linkedIdentifiedId = Guid.NewGuid();
        var linkedUnidentifiedId = Guid.NewGuid();

        _context.IndexedFiles.AddRange(
            new IndexedFile
            {
                Id = identifiedOrphanId,
                LibraryId = _libraryId,
                Name = "identified-orphan",
                Extension = ".mkv",
                Path = "/media/identified-orphan.mkv",
                Hash = 1u,
                Size = 100,
                MediaId = null,
                Identification = new MediaIdentification("Known Title") { ReleaseYear = new DateOnly(2020, 1, 1) }
            },
            new IndexedFile
            {
                Id = unidentifiedOrphanId,
                LibraryId = _libraryId,
                Name = "unidentified-orphan",
                Extension = ".mkv",
                Path = "/media/unidentified-orphan.mkv",
                Hash = 2u,
                Size = 100,
                MediaId = null,
                Identification = null
            },
            new IndexedFile
            {
                Id = linkedIdentifiedId,
                LibraryId = _libraryId,
                Name = "linked",
                Extension = ".mkv",
                Path = "/media/linked.mkv",
                Hash = 3u,
                Size = 100,
                MediaId = AddMovie("Linked Movie", 2020),
                Identification = new MediaIdentification("Linked Movie") { ReleaseYear = new DateOnly(2020, 1, 1) }
            },
            new IndexedFile
            {
                Id = linkedUnidentifiedId,
                LibraryId = _libraryId,
                Name = "linked-unidentified",
                Extension = ".mkv",
                Path = "/media/linked-unidentified.mkv",
                Hash = 4u,
                Size = 100,
                MediaId = AddMovie("Linked Unidentified", 2021),
                Identification = null
            });
        await _context.SaveChangesAsync();

        var byOrphan = await _handler.Handle(
            new GetDiagnosticItemsQuery
            {
                EntityType = DiagnosticEntityType.IndexedFile,
                Issues = [DiagnosticIssue.OrphanFile],
                PageNumber = 1,
                PageSize = 50
            },
            CancellationToken.None);

        byOrphan.TotalCount.Should().Be(2);
        byOrphan.Items.Should().HaveCount(2);
        byOrphan.Items.Select(i => i.EntityId).Should().BeEquivalentTo([identifiedOrphanId, unidentifiedOrphanId]);
        byOrphan.Items.Select(i => i.EntityId).Should().NotContain(linkedUnidentifiedId);
        byOrphan.Items.Should().OnlyContain(i =>
            i.Issues.Count == 1 && i.Issues[0] == DiagnosticIssue.OrphanFile);
        byOrphan.Items.Should().NotContain(i => i.Issues.Contains(DiagnosticIssue.UnidentifiedFile));

        var identified = byOrphan.Items.Single(i => i.EntityId == identifiedOrphanId);
        identified.Severity.Should().Be(DiagnosticSeverity.Error);

        var unidentified = byOrphan.Items.Single(i => i.EntityId == unidentifiedOrphanId);
        unidentified.Severity.Should().Be(DiagnosticSeverity.Error);

        var byUnidentifiedAlias = await _handler.Handle(
            new GetDiagnosticItemsQuery
            {
                EntityType = DiagnosticEntityType.IndexedFile,
                Issue = DiagnosticIssue.UnidentifiedFile,
                PageNumber = 1,
                PageSize = 50
            },
            CancellationToken.None);

        byUnidentifiedAlias.TotalCount.Should().Be(2);
        byUnidentifiedAlias.Items.Select(i => i.EntityId)
            .Should().BeEquivalentTo([identifiedOrphanId, unidentifiedOrphanId]);
        byUnidentifiedAlias.Items.Should().OnlyContain(i => i.Issues[0] == DiagnosticIssue.OrphanFile);
    }

    [Test]
    public async Task Handle_ShouldNotListMissingFiles()
    {
        // Leaf media with availability but no IndexedFile used to surface MissingFiles.
        AddMovie("No File Media", 2020);
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(
            new GetDiagnosticItemsQuery
            {
                EntityType = DiagnosticEntityType.Media,
                Issues = [DiagnosticIssue.MissingFiles],
                PageNumber = 1,
                PageSize = 50
            },
            CancellationToken.None);

        result.TotalCount.Should().Be(0);
        result.Items.Should().BeEmpty();
    }

    [Test]
    public async Task Handle_ShouldNotFlagEpisode_WhenItHasNoGenres()
    {
        var serieId = Guid.NewGuid();
        var seasonId = Guid.NewGuid();
        var episodeId = Guid.NewGuid();
        var episodeWithoutId = Guid.NewGuid();
        _context.Medias.AddRange(
            new Serie { Id = serieId, Title = "Show" },
            new SerieSeason { Id = seasonId, SerieId = serieId, SeasonNumber = 1, Title = "S1", Overview = "Season" },
            new SerieEpisode
            {
                Id = episodeId,
                SerieId = serieId,
                SeasonId = seasonId,
                EpisodeNumber = 1,
                Title = "Pilot",
                Overview = "Filled"
            },
            new SerieEpisode
            {
                Id = episodeWithoutId,
                SerieId = serieId,
                SeasonId = seasonId,
                EpisodeNumber = 2,
                Title = "Second",
                Overview = "Also filled"
            });
        _context.MediaLibraryAvailabilities.AddRange(
            new MediaLibraryAvailability { LibraryId = _libraryId, MediaId = seasonId },
            new MediaLibraryAvailability { LibraryId = _libraryId, MediaId = episodeId },
            new MediaLibraryAvailability { LibraryId = _libraryId, MediaId = episodeWithoutId });
        AddExternalId(seasonId, "tmdb", "98");
        AddExternalId(episodeId, "tmdb", "99");

        var movieId = AddMovie("Needs Genres", 2020);
        AddExternalId(movieId, "tmdb", "100");
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(
            new GetDiagnosticItemsQuery
            {
                EntityType = DiagnosticEntityType.Media,
                Issue = DiagnosticIssue.MissingMetadata,
                PageNumber = 1,
                PageSize = 20
            },
            CancellationToken.None);

        result.Items.Select(i => i.EntityId).Should().BeEquivalentTo([movieId]);
    }

    [Test]
    public async Task Handle_ShouldFlagArtistMissingMetadata_OnlyWhenFormationDateIsMissing()
    {
        var missing = new MusicArtist { Id = Guid.NewGuid(), Title = "No Date" };
        var dated = new MusicArtist
        {
            Id = Guid.NewGuid(),
            Title = "Dated",
            ReleaseDate = new DateOnly(1990, 5, 1)
        };
        var shell = new MusicArtist { Id = Guid.NewGuid(), Title = "Import Shell" };
        var missingAlbum = new MusicAlbum { Id = Guid.NewGuid(), Title = "A", ArtistId = missing.Id };
        var shellAlbum = new MusicAlbum { Id = Guid.NewGuid(), Title = "Shell", ArtistId = shell.Id };
        _context.Medias.AddRange(missing, dated, shell, missingAlbum, shellAlbum);
        _context.IndexedFiles.Add(new IndexedFile
        {
            Id = Guid.NewGuid(),
            LibraryId = _libraryId,
            MediaId = missingAlbum.Id,
            Name = "track",
            Extension = ".flac",
            Path = "/music/a/track.flac",
            Hash = 1,
            Size = 1
        });
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(
            new GetDiagnosticItemsQuery
            {
                EntityType = DiagnosticEntityType.Media,
                Issue = DiagnosticIssue.MissingMetadata,
                PageNumber = 1,
                PageSize = 20
            },
            CancellationToken.None);

        result.Items.Select(i => i.EntityId).Should().BeEquivalentTo([missing.Id]);
    }

    [Test]
    public async Task Handle_ShouldListAlbumWithReviewPayload_WhenIdentificationWaitsForReview()
    {
        var candidates = MusicAlbumCandidateSummarySerializer.Serialize(
        [
            new MusicAlbumCandidateSummary
            {
                ExternalId = "rg-1",
                ReleaseId = "rel-1",
                Title = "Discovery",
                ArtistName = "Daft Punk",
                Year = 2001,
                TrackCount = 14,
                Score = 0.72,
                Source = MusicIdentificationSource.TagSearch
            },
            new MusicAlbumCandidateSummary
            {
                ExternalId = "rg-2",
                Title = "Discovery (Remixes)",
                Score = 0.55,
                Source = MusicIdentificationSource.FolderSearch
            }
        ]);
        var toReview = AddAlbum(
            "Discovery",
            album =>
            {
                album.IdentificationReviewReason = MusicIdentificationReviewReason.AmbiguousMatch;
                album.IdentificationConfidence = MusicIdentificationConfidence.Low;
                album.IdentificationScore = 0.72;
                album.IdentificationSource = MusicIdentificationSource.TagSearch;
                album.IdentificationCandidates = candidates;
            });
        var settled = AddAlbum(
            "Homework",
            album =>
            {
                album.IdentificationSource = MusicIdentificationSource.EmbeddedId;
                album.IdentificationConfidence = MusicIdentificationConfidence.High;
            });
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(
            new GetDiagnosticItemsQuery
            {
                EntityType = DiagnosticEntityType.Media,
                PageNumber = 1,
                PageSize = 50
            },
            CancellationToken.None);

        var item = result.Items.Should().ContainSingle(i => i.EntityId == toReview).Subject;
        item.Issues.Should().Contain(DiagnosticIssue.MusicIdentificationReview);
        item.MediaType.Should().Be(MediaType.MusicAlbum);
        item.MusicIdentificationReview.Should().NotBeNull();
        item.MusicIdentificationReview!.Reason.Should().Be(MusicIdentificationReviewReason.AmbiguousMatch);
        item.MusicIdentificationReview.Confidence.Should().Be(MusicIdentificationConfidence.Low);
        item.MusicIdentificationReview.Score.Should().Be(0.72);
        item.MusicIdentificationReview.Source.Should().Be(MusicIdentificationSource.TagSearch);
        item.MusicIdentificationReview.Candidates.Select(c => c.ExternalId).Should().Equal("rg-1", "rg-2");
        item.MusicIdentificationReview.Candidates[0].TrackCount.Should().Be(14);

        // The settled album is still listed (no cover, no external id) but not for a review.
        var other = result.Items.Should().ContainSingle(i => i.EntityId == settled).Subject;
        other.Issues.Should().NotContain(DiagnosticIssue.MusicIdentificationReview);
        other.MusicIdentificationReview.Should().BeNull();
    }

    [Test]
    public async Task Handle_ShouldPageOnlyAlbumsToReview_WhenFilteringByMusicIdentificationReview()
    {
        // Rows with other issues sort first and must not consume the page or inflate the total.
        for (var i = 0; i < 10; i++)
            AddMovie($"Alpha {i:D2}", 2020);
        AddAlbum("Alpha Settled", _ => { });

        var reviewIds = new List<Guid>();
        for (var i = 1; i <= 3; i++)
        {
            reviewIds.Add(AddAlbum(
                $"Zulu Review {i}",
                album => album.IdentificationReviewReason = MusicIdentificationReviewReason.NoMatch));
        }

        await _context.SaveChangesAsync();

        var firstPage = await _handler.Handle(
            new GetDiagnosticItemsQuery
            {
                Issue = DiagnosticIssue.MusicIdentificationReview,
                PageNumber = 1,
                PageSize = 2
            },
            CancellationToken.None);
        var secondPage = await _handler.Handle(
            new GetDiagnosticItemsQuery
            {
                Issues = [DiagnosticIssue.MusicIdentificationReview],
                PageNumber = 2,
                PageSize = 2
            },
            CancellationToken.None);

        firstPage.TotalCount.Should().Be(3);
        firstPage.Items.Should().HaveCount(2);
        secondPage.TotalCount.Should().Be(3);
        secondPage.Items.Should().HaveCount(1);
        firstPage.Items.Concat(secondPage.Items).Select(i => i.EntityId).Should().BeEquivalentTo(reviewIds);
        firstPage.Items.Concat(secondPage.Items).Should().OnlyContain(i =>
            i.Issues.Count == 1
            && i.Issues[0] == DiagnosticIssue.MusicIdentificationReview
            && i.Severity == DiagnosticSeverity.Warning
            && i.MusicIdentificationReview != null
            && i.MusicIdentificationReview.Reason == MusicIdentificationReviewReason.NoMatch
            && i.MusicIdentificationReview.Candidates.Count == 0);
    }

    [Test]
    public async Task Handle_ShouldSkipAlbumToReview_WhenItHasNoFileOrLibraryIsFederated()
    {
        var peerId = Guid.NewGuid();
        var peerLibraryId = Guid.NewGuid();
        _context.PeerServers.Add(new PeerServer { Id = peerId, Name = "Peer", BaseUrl = "https://peer.test" });
        _context.Libraries.Add(new Library
        {
            Id = peerLibraryId,
            LibraryGroupId = _libraryGroupId,
            Title = "Peer Music",
            MediaType = LibraryMediaType.Music,
            RootPath = "/peer",
            MetadataProviderName = "musicbrainz",
            MetadataLanguage = "fr",
            MetadataFallbackLanguage = "en",
            PeerServerId = peerId
        });

        var local = AddAlbum(
            "Local",
            album => album.IdentificationReviewReason = MusicIdentificationReviewReason.UnconfirmedMatch);
        AddAlbum(
            "Shell",
            album => album.IdentificationReviewReason = MusicIdentificationReviewReason.NoMatch,
            withFile: false);
        AddAlbum(
            "Remote",
            album => album.IdentificationReviewReason = MusicIdentificationReviewReason.NoMatch,
            libraryId: peerLibraryId);
        await _context.SaveChangesAsync();

        var filtered = await _handler.Handle(
            new GetDiagnosticItemsQuery
            {
                Issue = DiagnosticIssue.MusicIdentificationReview,
                PageNumber = 1,
                PageSize = 20
            },
            CancellationToken.None);
        var unfiltered = await _handler.Handle(
            new GetDiagnosticItemsQuery
            {
                EntityType = DiagnosticEntityType.Media,
                PageNumber = 1,
                PageSize = 20
            },
            CancellationToken.None);

        filtered.TotalCount.Should().Be(1);
        filtered.Items.Should().ContainSingle().Which.EntityId.Should().Be(local);
        unfiltered.Items
            .Where(i => i.Issues.Contains(DiagnosticIssue.MusicIdentificationReview))
            .Select(i => i.EntityId)
            .Should().Equal(local);
    }

    [Test]
    public async Task Handle_ShouldRespectLibraryFilter_WhenFilteringByMusicIdentificationReview()
    {
        var otherLibraryId = Guid.NewGuid();
        _context.Libraries.Add(new Library
        {
            Id = otherLibraryId,
            LibraryGroupId = _libraryGroupId,
            Title = "Other Music",
            MediaType = LibraryMediaType.Music,
            RootPath = "/other",
            MetadataProviderName = "musicbrainz",
            MetadataLanguage = "fr",
            MetadataFallbackLanguage = "en"
        });

        var inLibrary = AddAlbum(
            "Here",
            album => album.IdentificationReviewReason = MusicIdentificationReviewReason.TagsAndFolderDisagree);
        AddAlbum(
            "Elsewhere",
            album => album.IdentificationReviewReason = MusicIdentificationReviewReason.TagsAndFolderDisagree,
            libraryId: otherLibraryId);
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(
            new GetDiagnosticItemsQuery
            {
                LibraryId = _libraryId,
                Issue = DiagnosticIssue.MusicIdentificationReview,
                PageNumber = 1,
                PageSize = 20
            },
            CancellationToken.None);

        result.TotalCount.Should().Be(1);
        result.Items.Should().ContainSingle().Which.EntityId.Should().Be(inLibrary);
    }

    [Test]
    public async Task Handle_ShouldDropReviewPayload_WhenAnotherIssueFilterHidesTheReview()
    {
        // The album also lacks a cover: filtering on pictures keeps the row without the review.
        var albumId = AddAlbum(
            "Two Issues",
            album => album.IdentificationReviewReason = MusicIdentificationReviewReason.AmbiguousMatch);
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(
            new GetDiagnosticItemsQuery
            {
                EntityType = DiagnosticEntityType.Media,
                Issue = DiagnosticIssue.MissingPictures,
                PageNumber = 1,
                PageSize = 20
            },
            CancellationToken.None);

        var item = result.Items.Should().ContainSingle(i => i.EntityId == albumId).Subject;
        item.Issues.Should().Equal(DiagnosticIssue.MissingPictures);
        item.MusicIdentificationReview.Should().BeNull();
    }

    [Test]
    public async Task Handle_ShouldNotFlagMissingExternalId_WhenAlbumIsKeptLocal()
    {
        var keptLocal = AddAlbum("Home Demo", album => album.IdentificationSource = MusicIdentificationSource.Local);
        var unidentified = AddAlbum("Never Identified", _ => { });
        await _context.SaveChangesAsync();

        var filtered = await _handler.Handle(
            new GetDiagnosticItemsQuery
            {
                Issue = DiagnosticIssue.MissingExternalId,
                PageNumber = 1,
                PageSize = 20
            },
            CancellationToken.None);
        var unfiltered = await _handler.Handle(
            new GetDiagnosticItemsQuery
            {
                EntityType = DiagnosticEntityType.Media,
                PageNumber = 1,
                PageSize = 20
            },
            CancellationToken.None);

        filtered.TotalCount.Should().Be(1);
        filtered.Items.Should().ContainSingle().Which.EntityId.Should().Be(unidentified);
        unfiltered.Items
            .Where(i => i.Issues.Contains(DiagnosticIssue.MissingExternalId))
            .Select(i => i.EntityId)
            .Should().Equal(unidentified);
        // Kept local is not a blanket dismiss: the album has no cover, and that still shows.
        unfiltered.Items.Should().ContainSingle(i => i.EntityId == keptLocal)
            .Which.Issues.Should().Equal(DiagnosticIssue.MissingPictures);
    }

    [Test]
    public async Task Handle_ShouldFillEveryPage_WhenSomeMediasOnlyLookLikeIssues()
    {
        // No genre and only a Spotify id: nothing an administrator can fix, so no row and no count.
        for (var i = 0; i < 12; i++)
            AddCompleteMovie($"Alpha {i:D2}", "spotify");

        var listed = new List<Guid>();
        for (var i = 0; i < 7; i++)
            listed.Add(AddCompleteMovie($"Bravo {i:D2}", "tmdb"));

        await _context.SaveChangesAsync();

        var pages = await ReadAllPagesAsync(entityType: null, severity: null);

        pages.Should().OnlyContain(page => page.TotalCount == 7);
        pages.Select(page => page.Items.Count).Should().Equal(5, 2);
        pages.SelectMany(page => page.Items).Select(item => item.EntityId).Should().BeEquivalentTo(listed);
    }

    [TestCase(DiagnosticSeverity.Error, 6)]
    [TestCase(DiagnosticSeverity.Warning, 3)]
    [TestCase(DiagnosticSeverity.Info, 16)]
    public async Task Handle_ShouldCountOnlyTheSeverity_WhenFilteringBySeverity(DiagnosticSeverity severity, int expected)
    {
        for (var i = 0; i < 10; i++)
            AddExternalId(AddMovie($"Alpha {i:D2}", 2000 + i), "tmdb", $"{i}");
        for (var i = 0; i < 3; i++)
            AddMovie($"Zulu {i}", 2020 + i);
        for (var i = 0; i < 3; i++)
            AddAlbum($"Yankee {i}", album => album.IdentificationReviewReason = MusicIdentificationReviewReason.NoMatch);
        await _context.SaveChangesAsync();

        var pages = await ReadAllPagesAsync(DiagnosticEntityType.Media, severity);

        var items = pages.SelectMany(page => page.Items).ToList();
        pages.Should().OnlyContain(page => page.TotalCount == expected);
        pages.SkipLast(1).Should().OnlyContain(page => page.Items.Count == 5);
        items.Should().HaveCount(expected).And.OnlyContain(item => item.Severity == severity);
    }

    [Test]
    public async Task Handle_ShouldKeepOneOrderAcrossPages_WhenSeveritiesAreMixed()
    {
        for (var i = 0; i < 10; i++)
            AddExternalId(AddMovie($"Alpha {i:D2}", 2000 + i), "tmdb", $"{i}");
        for (var i = 0; i < 8; i++)
            AddMovie($"Zulu {i}", 2010 + i);
        await _context.SaveChangesAsync();

        var items = (await ReadAllPagesAsync(entityType: null, severity: null))
            .SelectMany(page => page.Items)
            .ToList();

        items.Select(item => item.EntityId).Should().OnlyHaveUniqueItems().And.HaveCount(18);
        items.Select(item => item.Severity).Should().BeInDescendingOrder();
        items.Take(8).Should().OnlyContain(item => item.EntityName.StartsWith("Zulu"));
    }

    [Test]
    public async Task Ignore_ShouldTakeTheLineOutOfEveryView_AndGiveItBack()
    {
        var kept = AddMovie("Kept", 2020);
        var ignored = AddMovie("Ignored", 2020);
        await _context.SaveChangesAsync();
        var before = await SummarizeAsync();

        (await IgnoreAsync(DiagnosticIssue.MissingExternalId, [ignored])).Should().Be(1);

        (await ListAsync(DiagnosticIssue.MissingExternalId)).Should().Equal(kept);
        (await ListAsync(DiagnosticIssue.MissingExternalId, ignored: true)).Should().Equal(ignored);
        // Another issue of the same title still shows.
        (await ListAsync(DiagnosticIssue.MissingPictures)).Should().BeEquivalentTo([kept, ignored]);
        var after = await SummarizeAsync();
        after.MediaMissingExternalIdCount.Should().Be(before.MediaMissingExternalIdCount - 1);
        after.MediaMissingPicturesCount.Should().Be(before.MediaMissingPicturesCount);

        (await IgnoreAsync(DiagnosticIssue.MissingExternalId, [ignored], ignore: false)).Should().Be(1);

        (await ListAsync(DiagnosticIssue.MissingExternalId)).Should().BeEquivalentTo([kept, ignored]);
        _context.IgnoredDiagnostics.Should().BeEmpty();
    }

    [Test]
    public async Task Ignore_ShouldCountTheTitleAsFineAndSkipItInRepairs()
    {
        var movie = AddMovie("No poster", 2020);
        AddExternalId(movie, "spotify", "1");
        AddFile(movie);
        await _context.SaveChangesAsync();

        await IgnoreAsync(DiagnosticIssue.MissingPictures, [movie]);

        var paths = Options.Create(new PathsConfiguration());
        var ids = await new DiagnosticIssueEntityResolver(_context, paths)
            .ResolveEntityIdsAsync(DiagnosticIssue.MissingPictures, null, CancellationToken.None);
        ids.Should().BeEmpty();
        var state = await new GetDiagnosticsStateQueryHandler(_context, paths)
            .Handle(new GetDiagnosticsStateQuery(), CancellationToken.None);
        state.IgnoredCount.Should().Be(1);
    }

    [Test]
    public async Task Ignore_ShouldHideTheGroupUntilANewCopyComes()
    {
        var first = AddMovie("Twin", 2020);
        var second = AddMovie("Twin again", 2021);
        AddExternalId(first, "tmdb", "7");
        AddExternalId(second, "tmdb", "7");
        await _context.SaveChangesAsync();
        var groups = new GetDuplicateGroupsQueryHandler(_context);

        await IgnoreAsync(DiagnosticIssue.DuplicateExternalId, [first, second]);
        (await groups.Handle(new GetDuplicateGroupsQuery(), CancellationToken.None)).TotalCount.Should().Be(0);
        (await IgnoreAsync(DiagnosticIssue.DuplicateExternalId, [first], ignore: false)).Should().Be(2, "the copies go together");
        await IgnoreAsync(DiagnosticIssue.DuplicateExternalId, [first]);

        AddExternalId(AddMovie("Third", 2022), "tmdb", "7");
        await _context.SaveChangesAsync();
        (await groups.Handle(new GetDuplicateGroupsQuery(), CancellationToken.None))
            .Groups.Should().ContainSingle().Which.Entries.Should().HaveCount(3);
    }

    [Test]
    public async Task Ignore_ShouldTakeEveryLineOfTheIssue_WhenNoneIsNamed()
    {
        AddMovie("Blue River", 2020);
        AddMovie("Blue Lake", 2020);
        var other = AddMovie("Red Lake", 2020);
        await _context.SaveChangesAsync();

        (await IgnoreAsync(DiagnosticIssue.MissingExternalId, ids: null, search: "blue")).Should().Be(2);

        (await ListAsync(DiagnosticIssue.MissingExternalId)).Should().Equal(other);
    }

    [Test]
    public async Task Ignore_ShouldFollowTheFolder_WhenAScanWritesItsIssueAgain()
    {
        AddScanIssue("/media/locked");
        await _context.SaveChangesAsync();
        await IgnoreAsync(DiagnosticIssue.InaccessiblePath, ids: null);

        _context.ScanIssues.RemoveRange(_context.ScanIssues);
        AddScanIssue("/media/locked");
        AddScanIssue("/media/other");
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(
            new GetDiagnosticItemsQuery { Issue = DiagnosticIssue.InaccessiblePath, PageNumber = 1, PageSize = 10 },
            CancellationToken.None);
        result.Items.Should().ContainSingle().Which.EntityName.Should().Be("/media/other");
    }

    [Test]
    public async Task Handle_ShouldNameTheOtherCopy_WhenAMovieIsAlsoASpecial()
    {
        var movie = AddMovie("The Film", 2020);
        AddExternalId(movie, "tmdb", "42");
        AddFile(movie);
        var serie = new Serie { Id = Guid.NewGuid(), Title = "The Show" };
        var season = new SerieSeason { Id = Guid.NewGuid(), Title = "Specials", SeasonNumber = 0, Serie = serie, SerieId = serie.Id };
        var special = new SerieEpisode
        {
            Id = Guid.NewGuid(),
            Title = "The Film (special)",
            EpisodeNumber = 5,
            Serie = serie,
            SerieId = serie.Id,
            Season = season,
            SeasonId = season.Id
        };
        _context.Medias.AddRange(serie, season, special);
        AddExternalId(special.Id, "tmdbmovie", "42");
        AddFile(special.Id);
        await _context.SaveChangesAsync();

        var result = await _handler.Handle(
            new GetDiagnosticItemsQuery { Issue = DiagnosticIssue.SuspectedDuplicateMedia, PageNumber = 1, PageSize = 10 },
            CancellationToken.None);

        result.Items.Select(i => i.EntityId).Should().BeEquivalentTo([movie, special.Id]);
        result.Items.Single(i => i.EntityId == movie).SpecialTwin.Should().BeEquivalentTo(new { IsSpecial = true, Name = "The Show - S00E05" });
        result.Items.Single(i => i.EntityId == special.Id).SpecialTwin!.Name.Should().Be("The Film");
        (await SummarizeAsync()).SuspectedDuplicateMediaCount.Should().Be(2);

        // Both copies go together.
        (await IgnoreAsync(DiagnosticIssue.SuspectedDuplicateMedia, [movie])).Should().Be(2);
        (await SummarizeAsync()).SuspectedDuplicateMediaCount.Should().Be(0);
    }

    private Task<int> IgnoreAsync(DiagnosticIssue issue, IReadOnlyList<Guid>? ids, bool ignore = true, string? search = null) =>
        new IgnoreDiagnosticItemsCommandHandler(_context, Options.Create(new PathsConfiguration())).Handle(
            new IgnoreDiagnosticItemsCommand { Issue = issue, EntityIds = ids, Ignored = ignore, Search = search },
            CancellationToken.None);

    private async Task<List<Guid>> ListAsync(DiagnosticIssue issue, bool ignored = false) =>
        (await _handler.Handle(
            new GetDiagnosticItemsQuery { Issue = issue, Ignored = ignored, PageNumber = 1, PageSize = 50 },
            CancellationToken.None)).Items.Select(i => i.EntityId).ToList();

    private async Task<LibraryHealthSummaryDto> SummarizeAsync() =>
        (await new GetDiagnosticsSummaryQueryHandler(_context, Options.Create(new PathsConfiguration()))
            .Handle(new GetDiagnosticsSummaryQuery(), CancellationToken.None)).Single(s => s.LibraryId == _libraryId);

    private void AddScanIssue(string path) => _context.ScanIssues.Add(new LibraryScanIssue
    {
        Id = Guid.NewGuid(),
        LibraryId = _libraryId,
        Path = path,
        ErrorMessage = "denied",
        DetectedAt = DateTimeOffset.UtcNow
    });

    private void AddFile(Guid mediaId) => _context.IndexedFiles.Add(new IndexedFile
    {
        Id = Guid.NewGuid(),
        LibraryId = _libraryId,
        MediaId = mediaId,
        Name = "file",
        Extension = ".mkv",
        Path = $"/media/{mediaId}/file.mkv",
        Hash = (uint)mediaId.GetHashCode(),
        Size = 1
    });

    private async Task<List<PaginatedList<DiagnosticItemDto>>> ReadAllPagesAsync(
        DiagnosticEntityType? entityType,
        DiagnosticSeverity? severity)
    {
        var pages = new List<PaginatedList<DiagnosticItemDto>>();
        do
        {
            pages.Add(await _handler.Handle(
                new GetDiagnosticItemsQuery
                {
                    EntityType = entityType,
                    Severity = severity,
                    PageNumber = pages.Count + 1,
                    PageSize = 5
                },
                CancellationToken.None));
        }
        while (pages[^1].HasNextPage);

        return pages;
    }

    private Guid AddCompleteMovie(string title, string providerName)
    {
        var id = AddMovie(title, 2020);
        AddExternalId(id, providerName, $"{providerName}-{title}");
        foreach (var type in new[] { MetadataPictureType.Poster, MetadataPictureType.Backdrop })
            _context.MetadataPictures.Add(new MetadataPicture { Id = Guid.NewGuid(), MediaId = id, Type = type });
        return id;
    }

    private Guid AddAlbum(string title, Action<MusicAlbum> configure, Guid? libraryId = null, bool withFile = true)
    {
        var album = new MusicAlbum { Id = Guid.NewGuid(), Title = title };
        configure(album);
        var targetLibraryId = libraryId ?? _libraryId;
        _context.Medias.Add(album);
        _context.MediaLibraryAvailabilities.Add(new MediaLibraryAvailability
        {
            LibraryId = targetLibraryId,
            MediaId = album.Id
        });

        if (withFile)
        {
            _context.IndexedFiles.Add(new IndexedFile
            {
                Id = Guid.NewGuid(),
                LibraryId = targetLibraryId,
                MediaId = album.Id,
                Name = title,
                Extension = ".flac",
                Path = $"/music/{album.Id}/track.flac",
                Hash = (uint)album.Id.GetHashCode(),
                Size = 1
            });
        }

        return album.Id;
    }

    private void SeedLibrary()
    {
        _libraryId = Guid.NewGuid();
        _libraryGroupId = Guid.NewGuid();

        _context.LibraryGroups.Add(new LibraryGroup
        {
            Id = _libraryGroupId,
            Title = "Movies",
            MediaType = LibraryMediaType.Movie
        });
        _context.Libraries.Add(new Library
        {
            Id = _libraryId,
            LibraryGroupId = _libraryGroupId,
            Title = "Movies",
            MediaType = LibraryMediaType.Movie,
            RootPath = "/media",
            MetadataProviderName = "tmdb",
            MetadataLanguage = "fr",
            MetadataFallbackLanguage = "en"
        });
    }

    private Guid AddMovie(string title, int year, Guid? libraryId = null)
    {
        var movie = new Movie
        {
            Id = Guid.NewGuid(),
            Title = title,
            ReleaseDate = new DateOnly(year, 6, 15)
        };
        _context.Medias.Add(movie);
        _context.MediaLibraryAvailabilities.Add(new MediaLibraryAvailability
        {
            LibraryId = libraryId ?? _libraryId,
            MediaId = movie.Id
        });
        return movie.Id;
    }

    private void AddExternalId(Guid mediaId, string providerName, string value) =>
        _context.ExternalIds.Add(new ExternalId
        {
            Id = Guid.NewGuid(),
            ProviderName = providerName,
            Value = value,
            MediaId = mediaId
        });
}
