using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Discovery.Commands.UpdateDiscoveryCard;
using K7.Server.Application.Features.Discovery.Queries.GetDiscoveryCard;
using K7.Server.Application.Features.LibraryGroups.Queries.GetLibraryGroups;
using K7.Server.Application.Features.MetadataPictures.Services;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Metadatas;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Settings;
using K7.Server.Infrastructure.Database.Context.Data;
using K7.Shared.Dtos.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace K7.Server.Application.UnitTests.Common.Services;

[TestFixture]
public class BackdropPickerTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private IUser _user = null!;
    private BackdropPicker _picker = null!;
    private LibraryGroup _group = null!;
    private Library _library = null!;

    [SetUp]
    public async Task SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();
        _context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options);
        await _context.Database.EnsureCreatedAsync();
        _user = Substitute.For<IUser>();
        _user.Id.Returns(_userId);
        _user.SharedProfileId.Returns((Guid?)null);
        _picker = new BackdropPicker(_context, _user, new MediaAccessFilter(_context));

        _group = new LibraryGroup { Id = Guid.NewGuid(), Title = "Movies", MediaType = LibraryMediaType.Movie };
        _library = new Library
        {
            Id = Guid.NewGuid(),
            LibraryGroupId = _group.Id,
            LibraryGroup = _group,
            MediaType = LibraryMediaType.Movie,
            Title = "Films",
            MetadataProviderName = "tmdb",
            MetadataLanguage = "fr",
            MetadataFallbackLanguage = "en"
        };
        _context.Users.Add(new User { Id = _userId });
        _context.Libraries.Add(_library);
        await _context.SaveChangesAsync();
    }

    [TearDown]
    public async Task TearDown()
    {
        await _context.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Test]
    public async Task GetLibraryGroups_ShouldTakeTheBackdropOfTheFirstVisibleTitle_WhenTheGroupHasNoPicture()
    {
        var hidden = await AddMovieAsync("Alien", MetadataPictureType.Backdrop, "#101010");
        await AddMovieAsync("Brazil", MetadataPictureType.Poster, "#202020");
        await AddMovieAsync("Dune", MetadataPictureType.Backdrop, "#404040");
        var expected = await AddMovieAsync("Casino", MetadataPictureType.Backdrop, "#303030");
        _context.UserMediaExclusions.Add(new UserMediaExclusion { UserId = _userId, MediaId = hidden.MediaId!.Value, IsAdminExcluded = true });
        await _context.SaveChangesAsync();

        var group = await ReadGroupAsync();

        group.DefaultCoverPictureId.Should().Be(expected.Id);
        group.DefaultCoverDominantColor.Should().Be("#303030");
        group.CoverPictureId.Should().BeNull();
    }

    [Test]
    public async Task GetLibraryGroups_ShouldGiveBothPictures_WhenTheGroupHasAChosenOne()
    {
        var backdrop = await AddMovieAsync("Alien", MetadataPictureType.Backdrop, "#101010");
        _context.MetadataPictures.Add(new MetadataPicture { Id = Guid.NewGuid(), Type = MetadataPictureType.Cover, LibraryGroupId = _group.Id, LocalPath = "/cover.jpg" });
        await _context.SaveChangesAsync();

        var group = await ReadGroupAsync();

        group.CoverPictureId.Should().NotBeNull();
        group.DefaultCoverPictureId.Should().Be(backdrop.Id, "the dialog shows what the card goes back to");
    }

    [Test]
    public async Task GetDiscoveryCard_ShouldFallBackToTheAutomaticPicture_WhenTheChosenOneIsGone()
    {
        var chosen = await AddMovieAsync("Alien", MetadataPictureType.Backdrop, "#101010");
        var settings = CreateSettings();
        var uploads = Substitute.For<ICoverPictureUploadService>();
        await new UpdateDiscoveryCardCommandHandler(_context, settings, uploads).Handle(new(chosen.Id, "#2A5BD0", " New here "), CancellationToken.None);
        var handler = new GetDiscoveryCardQueryHandler(_context, settings, _picker);

        var card = await handler.Handle(new(), CancellationToken.None);
        card.PictureId.Should().Be(chosen.Id);
        card.Color.Should().Be("#2A5BD0");
        card.Description.Should().Be("New here");

        _context.MetadataPictures.Remove(chosen);
        await _context.SaveChangesAsync();
        var other = await AddMovieAsync("Brazil", MetadataPictureType.Backdrop, "#202020");

        card = await handler.Handle(new(), CancellationToken.None);
        card.PictureId.Should().BeNull();
        card.DefaultPictureId.Should().Be(other.Id);
    }

    [Test]
    public async Task UpdateDiscoveryCard_ShouldRemoveOnlyTheImportedPicture_WhenItIsReplaced()
    {
        var settings = CreateSettings();
        var uploads = Substitute.For<ICoverPictureUploadService>();
        var handler = new UpdateDiscoveryCardCommandHandler(_context, settings, uploads);
        var id = Guid.NewGuid();
        _context.MetadataPictures.Add(new MetadataPicture { Id = id, Type = MetadataPictureType.Cover, LocalPath = $"/data/discovery-card/{id}/cover.jpg" });
        var backdrop = await AddMovieAsync("Alien", MetadataPictureType.Backdrop, "#101010");

        await handler.Handle(new(id, null), CancellationToken.None);
        await handler.Handle(new(backdrop.Id, null), CancellationToken.None);
        await handler.Handle(new(null, null), CancellationToken.None);

        uploads.Received(1).RemoveExistingCover(Arg.Any<MetadataPicture>(), Arg.Any<string>(), Arg.Any<Guid>());
        uploads.Received(1).RemoveExistingCover(Arg.Is<MetadataPicture>(p => p.Id == id), "discovery-card", id);
    }

    [TestCase("pg-13")]
    [TestCase(null)]
    public async Task Pictures_ShouldStayEmpty_WhenNoTitleIsRatedForEveryone(string? rating)
    {
        await AddMovieAsync("Alien", MetadataPictureType.Backdrop, "#101010", rating);

        (await ReadGroupAsync()).DefaultCoverPictureId.Should().BeNull();
        (await _picker.LatestAsync(CancellationToken.None)).Should().BeNull();
    }

    private static IServerSettingsService CreateSettings()
    {
        var settings = Substitute.For<IServerSettingsService>();
        string? stored = null;
        settings.SetAsync(ServerSettingKeys.DiscoveryCard, Arg.Do<string>(json => stored = json), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        settings.GetAsync(ServerSettingKeys.DiscoveryCard, Arg.Any<CancellationToken>()).Returns(_ => stored);
        return settings;
    }

    private async Task<LibraryGroupDto> ReadGroupAsync()
    {
        _context.ChangeTracker.Clear();
        return (await new GetLibraryGroupsQueryHandler(_context, _user, _picker).Handle(new(), CancellationToken.None)).Single();
    }

    private async Task<MetadataPicture> AddMovieAsync(string title, MetadataPictureType type, string color, string? rating = "g")
    {
        var movie = new Movie { Id = Guid.NewGuid(), Title = title };
        var picture = new MetadataPicture { Id = Guid.NewGuid(), MediaId = movie.Id, Type = type, DominantColor = color, LocalPath = $"/{title}.jpg" };
        _context.Medias.Add(movie);
        if (rating is not null)
        {
            var tag = await _context.MetadataTags.FirstOrDefaultAsync(t => t.NormalizedKey == rating)
                ?? new MetadataTag { Id = Guid.NewGuid(), Kind = MetadataTagKind.ContentRating, NormalizedKey = rating, DisplayName = rating };
            movie.MetadataTags.Add(new MediaMetadataTag { MediaId = movie.Id, MetadataTag = tag });
        }
        _context.MediaLibraryAvailabilities.Add(new MediaLibraryAvailability { MediaId = movie.Id, LibraryId = _library.Id });
        _context.MetadataPictures.Add(picture);
        await _context.SaveChangesAsync();
        return picture;
    }
}
