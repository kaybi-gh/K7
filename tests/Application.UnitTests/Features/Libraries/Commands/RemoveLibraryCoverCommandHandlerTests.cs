using Ardalis.GuardClauses;
using K7.Server.Application.Features.Libraries.Commands.RemoveLibraryCover;
using K7.Server.Application.Features.MetadataPictures.Services;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.Database.Context.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.UnitTests.Features.Libraries.Commands;

[TestFixture]
public class RemoveLibraryCoverCommandHandlerTests
{
    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private ICoverPictureUploadService _coverUpload = null!;
    private RemoveLibraryCoverCommandHandler _handler = null!;

    [SetUp]
    public async Task SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();
        _context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(_connection)
            .Options);
        await _context.Database.EnsureCreatedAsync();
        _coverUpload = Substitute.For<ICoverPictureUploadService>();
        _coverUpload
            .When(c => c.RemoveExistingCover(Arg.Any<MetadataPicture>(), "library-groups", Arg.Any<Guid>()))
            .Do(call => _context.MetadataPictures.Remove(call.Arg<MetadataPicture>()));
        _handler = new RemoveLibraryCoverCommandHandler(_context, _coverUpload);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _context.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Test]
    public async Task Handle_ShouldRemoveTheCoverAndKeepTheGroup_WhenTheGroupHasOne()
    {
        var group = await AddGroupAsync();
        _context.MetadataPictures.Add(new MetadataPicture
        {
            Id = Guid.NewGuid(),
            Type = MetadataPictureType.Cover,
            LibraryGroupId = group.Id
        });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        await _handler.Handle(new RemoveLibraryCoverCommand(group.Id), CancellationToken.None);

        (await _context.MetadataPictures.CountAsync()).Should().Be(0);
        (await _context.LibraryGroups.CountAsync()).Should().Be(1);
    }

    [Test]
    public async Task Handle_ShouldDoNothing_WhenTheGroupHasNoCover()
    {
        var group = await AddGroupAsync();

        await _handler.Handle(new RemoveLibraryCoverCommand(group.Id), CancellationToken.None);

        _coverUpload.DidNotReceiveWithAnyArgs().RemoveExistingCover(default!, default!, default);
    }

    [Test]
    public async Task Handle_ShouldThrow_WhenTheGroupDoesNotExist()
    {
        var act = () => _handler.Handle(new RemoveLibraryCoverCommand(Guid.NewGuid()), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    private async Task<LibraryGroup> AddGroupAsync()
    {
        var group = new LibraryGroup { Id = Guid.NewGuid(), Title = "Films", MediaType = LibraryMediaType.Movie };
        _context.LibraryGroups.Add(group);
        await _context.SaveChangesAsync();
        return group;
    }
}
