using Ardalis.GuardClauses;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Playlists.Commands.SetPlaylistOrder;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Playlists;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.Database.Context.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.UnitTests.Features.Playlists.Commands;

[TestFixture]
public class SetPlaylistOrderCommandHandlerTests
{
    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private IUser _currentUser = null!;
    private SetPlaylistOrderCommandHandler _handler = null!;
    private Guid _userId;
    private Guid _playlistId;
    private readonly List<Guid> _itemIds = [];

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

        _userId = Guid.NewGuid();
        _playlistId = Guid.NewGuid();

        _context.Users.Add(new User { Id = _userId, DisplayName = "owner" });
        _context.Playlists.Add(new Playlist
        {
            Id = _playlistId,
            Title = "Movies",
            MediaType = MediaType.Movie,
            UserId = _userId
        });
        _itemIds.Clear();
        for (var order = 0; order < 4; order++)
        {
            var movie = new Movie { Id = Guid.NewGuid(), Title = $"Film {order}" };
            var item = new PlaylistItem { Id = Guid.NewGuid(), PlaylistId = _playlistId, MediaId = movie.Id, Order = order };
            _context.Medias.Add(movie);
            _context.PlaylistItems.Add(item);
            _itemIds.Add(item.Id);
        }

        _context.SaveChanges();

        _currentUser = Substitute.For<IUser>();
        _currentUser.Id.Returns(_userId);
        _handler = new SetPlaylistOrderCommandHandler(_context, _currentUser);
    }

    [TearDown]
    public void TearDown()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private async Task<List<Guid>> OrderedIdsAsync() =>
        await _context.PlaylistItems.AsNoTracking().Where(i => i.PlaylistId == _playlistId).OrderBy(i => i.Order).Select(i => i.Id).ToListAsync();

    [Test]
    public async Task Handle_ShouldGiveTheItemsTheOrderAsked()
    {
        List<Guid> asked = [_itemIds[3], _itemIds[0], _itemIds[2], _itemIds[1]];

        await _handler.Handle(new SetPlaylistOrderCommand { PlaylistId = _playlistId, ItemIds = asked }, CancellationToken.None);

        (await OrderedIdsAsync()).Should().Equal(asked);
    }

    [Test]
    public async Task Handle_ShouldKeepThePlaceOfTheItemsNotNamed()
    {
        await _handler.Handle(
            new SetPlaylistOrderCommand { PlaylistId = _playlistId, ItemIds = [_itemIds[3], Guid.NewGuid(), _itemIds[0]] },
            CancellationToken.None);

        (await OrderedIdsAsync()).Should().Equal(_itemIds[3], _itemIds[1], _itemIds[2], _itemIds[0]);
    }

    [Test]
    public async Task Handle_ShouldThrowNotFound_WhenThePlaylistIsOfAnotherUser()
    {
        _currentUser.Id.Returns(Guid.NewGuid());

        var act = () => _handler.Handle(
            new SetPlaylistOrderCommand { PlaylistId = _playlistId, ItemIds = _itemIds },
            CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public void Validator_ShouldRefuseAnItemListedTwice()
    {
        var result = new SetPlaylistOrderCommandValidator().Validate(
            new SetPlaylistOrderCommand { PlaylistId = _playlistId, ItemIds = [_itemIds[0], _itemIds[0]] });

        result.IsValid.Should().BeFalse();
    }
}
