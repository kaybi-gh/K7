using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.Database.Context.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.UnitTests.Services;

[TestFixture]
public class LibraryNotificationAudienceTests
{
    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private LibraryNotificationAudience _audience = null!;
    private readonly Dictionary<string, IReadOnlyList<string>> _roles = [];

    private Guid _privateLibraryId;
    private Guid _publicLibraryId;
    private Guid _aliceId;
    private Guid _albumId;
    private Guid _trackId;
    private Guid _movieId;
    private Guid _orphanId;

    [SetUp]
    public async Task SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(_connection)
            .Options;
        _context = new ApplicationDbContext(options);
        await _context.Database.EnsureCreatedAsync();

        _privateLibraryId = Guid.NewGuid();
        _publicLibraryId = Guid.NewGuid();
        _aliceId = Guid.NewGuid();
        var bobId = Guid.NewGuid();
        var adminId = Guid.NewGuid();
        var caraId = Guid.NewGuid();
        var deletedId = Guid.NewGuid();
        _albumId = Guid.NewGuid();
        _trackId = Guid.NewGuid();
        _movieId = Guid.NewGuid();
        _orphanId = Guid.NewGuid();

        var musicGroupId = Guid.NewGuid();
        var movieGroupId = Guid.NewGuid();
        _context.LibraryGroups.AddRange(
            new LibraryGroup { Id = musicGroupId, Title = "Music", MediaType = LibraryMediaType.Music },
            new LibraryGroup { Id = movieGroupId, Title = "Movies", MediaType = LibraryMediaType.Movie });
        _context.Libraries.AddRange(
            Library(_privateLibraryId, musicGroupId, LibraryMediaType.Music, "Private"),
            Library(_publicLibraryId, movieGroupId, LibraryMediaType.Movie, "Public"));

        _context.Users.AddRange(
            User(_aliceId, "alice"),
            User(bobId, "bob"),
            User(adminId, "admin"),
            User(caraId, "cara"),
            User(deletedId, "deleted", deleted: true),
            new User { Id = Guid.NewGuid(), DisplayName = "local" });
        _context.UserLibraryExclusions.AddRange(
            new UserLibraryExclusion { UserId = bobId, LibraryId = _privateLibraryId, IsSelfExcluded = true },
            new UserLibraryExclusion { UserId = caraId, LibraryId = _publicLibraryId, IsAdminExcluded = true });

        _context.Medias.Add(new MusicAlbum { Id = _albumId, Title = "Board Minutes" });
        _context.Medias.Add(new MusicTrack { Id = _trackId, Title = "Secret", AlbumId = _albumId });
        _context.Medias.Add(new Movie { Id = _movieId, Title = "Public" });
        _context.IndexedFiles.Add(new IndexedFile
        {
            LibraryId = _privateLibraryId,
            MediaId = _trackId,
            Name = "secret",
            Extension = ".mp3",
            Path = "/private/secret.mp3",
            Hash = 1,
            Size = 1
        });
        _context.MediaLibraryAvailabilities.Add(new MediaLibraryAvailability
        {
            MediaId = _movieId,
            LibraryId = _publicLibraryId
        });
        await _context.SaveChangesAsync();

        _roles["alice"] = [Roles.User];
        _roles["bob"] = [Roles.User];
        _roles["admin"] = [Roles.Administrator];
        _roles["cara"] = [Roles.User];
        _roles["deleted"] = [Roles.User];

        var identity = Substitute.For<IIdentityService>();
        identity.GetRolesAsync(Arg.Any<IEnumerable<string>>())
            .Returns(_ => (IReadOnlyDictionary<string, IReadOnlyList<string>>)_roles);

        _audience = new LibraryNotificationAudience(_context, identity, new BoundedMemoryCache());
    }

    [TearDown]
    public async Task TearDown()
    {
        await _context.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Test]
    public async Task Partition_ShouldHidePrivateTitles_WhenTheUserIsExcluded()
    {
        var items = new LibraryNotificationTarget[]
        {
            new(_albumId, null),
            new(_trackId, _privateLibraryId),
            new(_movieId, null),
            new(_orphanId, null)
        };

        var visible = await VisibleMediaIdsAsync(items);

        visible["alice"].Should().BeEquivalentTo([_albumId, _trackId, _movieId]);
        visible["bob"].Should().BeEquivalentTo([_movieId]);
        visible["cara"].Should().BeEquivalentTo([_albumId, _trackId]);
        visible["admin"].Should().BeEquivalentTo([_albumId, _trackId, _movieId, _orphanId]);
        visible.Should().NotContainKey("deleted");
    }

    [Test]
    public async Task RecipientsForLibrary_ShouldOmitExcludedUsers()
    {
        var privateRecipients = await _audience.RecipientsForLibraryAsync(_privateLibraryId);
        var publicRecipients = await _audience.RecipientsForLibraryAsync(_publicLibraryId);

        privateRecipients.Should().BeEquivalentTo(["alice", "admin", "cara"]);
        publicRecipients.Should().BeEquivalentTo(["alice", "bob", "admin"]);
    }

    [Test]
    public async Task RecipientsForLibrary_ShouldKeepMembership_UntilTheCacheExpires()
    {
        var before = await _audience.RecipientsForLibraryAsync(_privateLibraryId);

        _context.UserLibraryExclusions.Add(new UserLibraryExclusion
        {
            UserId = _aliceId,
            LibraryId = _privateLibraryId,
            IsSelfExcluded = true
        });
        await _context.SaveChangesAsync();

        var cached = await _audience.RecipientsForLibraryAsync(_privateLibraryId);

        before.Should().Contain("alice");
        cached.Should().Contain("alice");
    }

    private async Task<Dictionary<string, HashSet<Guid>>> VisibleMediaIdsAsync(
        IReadOnlyList<LibraryNotificationTarget> items)
    {
        var slices = await _audience.PartitionAsync(items);
        var visible = new Dictionary<string, HashSet<Guid>>();
        foreach (var slice in slices)
        {
            var mediaIds = slice.ItemIndexes.Select(index => items[index].MediaId).ToHashSet();
            foreach (var identityUserId in slice.IdentityUserIds)
                visible[identityUserId] = mediaIds;
        }

        return visible;
    }

    private static User User(Guid id, string identityUserId, bool deleted = false) => new()
    {
        Id = id,
        IdentityUserId = identityUserId,
        DisplayName = identityUserId,
        DeletedAt = deleted ? DateTimeOffset.UtcNow : null
    };

    private static Library Library(Guid id, Guid groupId, LibraryMediaType mediaType, string title) => new()
    {
        Id = id,
        LibraryGroupId = groupId,
        MediaType = mediaType,
        Title = title,
        MetadataProviderName = "local",
        MetadataLanguage = "fr",
        MetadataFallbackLanguage = "en"
    };
}
