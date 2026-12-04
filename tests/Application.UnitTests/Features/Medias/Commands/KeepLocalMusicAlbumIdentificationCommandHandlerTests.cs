using K7.Server.Application.Features.BackgroundTasks.Commands.CreateBackgroundTask;
using K7.Server.Application.Features.Medias.Commands.KeepLocalMusicAlbumIdentification;
using K7.Server.Application.Features.Medias.Commands.RefreshMediaMetadatas;
using K7.Server.Application.Features.Medias.Commands.ReidentifyMedia;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Models;
using K7.Server.Infrastructure.Database.Context.Data;
using MediatR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NotFoundException = Ardalis.GuardClauses.NotFoundException;

namespace K7.Server.Application.UnitTests.Features.Medias.Commands;

[TestFixture]
public class KeepLocalMusicAlbumIdentificationCommandHandlerTests
{
    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private Guid _libraryId;

    [SetUp]
    public void SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _context = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();

        var groupId = Guid.NewGuid();
        _libraryId = Guid.NewGuid();
        _context.LibraryGroups.Add(new LibraryGroup { Id = groupId, Title = "Music", MediaType = LibraryMediaType.Music });
        _context.Libraries.Add(new Library
        {
            Id = _libraryId,
            LibraryGroupId = groupId,
            Title = "Music",
            MediaType = LibraryMediaType.Music,
            RootPath = "/music",
            MetadataProviderName = "musicbrainz",
            MetadataLanguage = "en",
            MetadataFallbackLanguage = "en"
        });
        _context.SaveChanges();
    }

    [TearDown]
    public void TearDown()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    [Test]
    public async Task Handle_ShouldSettleAlbumOnLocalData_WhenAlbumIsUnderReview()
    {
        var album = await AddAlbumUnderReviewAsync();
        var handler = new KeepLocalMusicAlbumIdentificationCommandHandler(_context);

        await handler.Handle(new KeepLocalMusicAlbumIdentificationCommand(album.Id), CancellationToken.None);

        var saved = await ReloadAsync(album.Id);
        saved.IdentificationSource.Should().Be(MusicIdentificationSource.Local);
        saved.IdentificationConfidence.Should().Be(MusicIdentificationConfidence.None);
        saved.IdentificationScore.Should().BeNull();
        saved.IdentificationReviewReason.Should().BeNull();
        saved.IdentificationCandidates.Should().BeNull();
        saved.HasSettledIdentification.Should().BeTrue();
        saved.Title.Should().Be("Fire Within");
    }

    [Test]
    public async Task Handle_ShouldRemoveProviderIdentity_ButKeepOtherIds()
    {
        var album = await AddAlbumUnderReviewAsync();
        var handler = new KeepLocalMusicAlbumIdentificationCommandHandler(_context);

        await handler.Handle(new KeepLocalMusicAlbumIdentificationCommand(album.Id), CancellationToken.None);

        var saved = await ReloadAsync(album.Id);
        saved.ExternalIds.Select(e => e.ProviderName).Should().Equal("spotify");
    }

    [Test]
    public async Task Handle_ShouldThrowNotFound_WhenAlbumDoesNotExist()
    {
        var handler = new KeepLocalMusicAlbumIdentificationCommandHandler(_context);

        var act = () => handler.Handle(
            new KeepLocalMusicAlbumIdentificationCommand(Guid.NewGuid()), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public void Validate_ShouldFail_WhenAlbumIdIsEmpty()
    {
        var validator = new KeepLocalMusicAlbumIdentificationCommandValidator();

        validator.Validate(new KeepLocalMusicAlbumIdentificationCommand(Guid.Empty)).IsValid.Should().BeFalse();
        validator.Validate(new KeepLocalMusicAlbumIdentificationCommand(Guid.NewGuid())).IsValid.Should().BeTrue();
    }

    [Test]
    public async Task Reidentify_ShouldMarkAlbumAsManual_WhenAdministratorPicksACandidate()
    {
        var album = await AddAlbumUnderReviewAsync();
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Any<CreateBackgroundTaskCommand>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Guid.NewGuid()));
        var handler = new ReidentifyMediaCommandHandler(_context, sender);

        await handler.Handle(
            new ReidentifyMediaCommand
            {
                MediaId = album.Id,
                SelectedProvider = "musicbrainz",
                SelectedExternalId = "rg-picked"
            },
            CancellationToken.None);

        var saved = await ReloadAsync(album.Id);
        saved.IdentificationSource.Should().Be(MusicIdentificationSource.Manual);
        saved.IdentificationConfidence.Should().Be(MusicIdentificationConfidence.High);
        saved.IdentificationReviewReason.Should().BeNull();
        saved.IdentificationCandidates.Should().BeNull();
        saved.HasSettledIdentification.Should().BeTrue();
        saved.AllowsOnlyLightEnrichment.Should().BeFalse();
        saved.ExternalIds.Should().Contain(e => e.ProviderName == "musicbrainz" && e.Value == "rg-picked");
        await sender.Received(1).Send(
            Arg.Is<CreateBackgroundTaskCommand>(c =>
                c.Request is RefreshMediaMetadatasCommand
                && ((RefreshMediaMetadatasCommand)c.Request).MetadataProviderExternalId == "rg-picked"),
            Arg.Any<CancellationToken>());
    }

    private async Task<MusicAlbum> ReloadAsync(Guid albumId)
    {
        _context.ChangeTracker.Clear();
        return await _context.Medias.OfType<MusicAlbum>()
            .Include(a => a.ExternalIds)
            .SingleAsync(a => a.Id == albumId);
    }

    private async Task<MusicAlbum> AddAlbumUnderReviewAsync()
    {
        var artist = new MusicArtist { Title = "Birdy", SortTitle = "Birdy" };
        var album = new MusicAlbum
        {
            Title = "Fire Within",
            Artist = artist,
            IdentificationSource = MusicIdentificationSource.RelaxedSearch,
            IdentificationConfidence = MusicIdentificationConfidence.Medium,
            IdentificationScore = 0.7,
            IdentificationReviewReason = MusicIdentificationReviewReason.UnconfirmedMatch,
            IdentificationCandidates = "[]"
        };
        album.ExternalIds.Add(new ExternalId { ProviderName = "musicbrainz", Value = "rg-guess" });
        album.ExternalIds.Add(new ExternalId { ProviderName = "musicbrainz-release", Value = "release-guess" });
        album.ExternalIds.Add(new ExternalId { ProviderName = "spotify", Value = "spotify-1" });
        var track = new MusicTrack { Title = "Wings", SortTitle = "Wings", Album = album, Artist = artist, TrackNumber = 1 };
        _context.Medias.AddRange(artist, album, track);
        await _context.SaveChangesAsync();

        _context.IndexedFiles.Add(new IndexedFile
        {
            Id = Guid.NewGuid(),
            LibraryId = _libraryId,
            Path = "/music/Birdy/Fire Within/01 - Wings.flac",
            ParentDirectory = "Fire Within",
            Name = "01 - Wings.flac",
            Extension = ".flac",
            Hash = 1,
            Size = 1,
            MediaId = track.Id,
            Identification = new MediaIdentification("Wings") { AlbumName = "Fire Within", ArtistName = "Birdy" }
        });
        await _context.SaveChangesAsync();
        return album;
    }
}
