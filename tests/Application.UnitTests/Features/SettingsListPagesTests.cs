using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Libraries.Queries.GetLibrariesPage;
using K7.Server.Application.Features.LibraryGroups.Queries.GetLibraryGroupsPage;
using K7.Server.Application.Features.Notifications.Queries.GetNotificationRulesPage;
using K7.Server.Application.Features.Restrictions.Queries.GetContentRestrictionProfilesPage;
using K7.Server.Application.Features.Scrobbling.Queries.GetUserScrobblerAccountsPage;
using K7.Server.Application.Features.Scrobbling.Services;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Notifications;
using K7.Server.Domain.Entities.Restrictions;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.Database.Context.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.UnitTests.Features;

/// <summary>The paged queries behind the shorter lists of the settings.</summary>
[TestFixture]
public class SettingsListPagesTests
{
    private readonly Guid _userId = Guid.NewGuid();

    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private IUser _user = null!;

    [SetUp]
    public async Task SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();
        _context = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options);
        await _context.Database.EnsureCreatedAsync();
        _user = Substitute.For<IUser>();
        _user.Id.Returns(_userId);
        _context.Users.Add(new User { Id = _userId });
        await _context.SaveChangesAsync();
    }

    [TearDown]
    public async Task TearDown()
    {
        await _context.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Test]
    public async Task Libraries_ShouldBeFilteredWithoutTheHiddenOnes_WhenPaged()
    {
        await AddLibrariesAsync();
        var handler = new GetLibrariesPageQueryHandler(_context, _user);

        async Task<string> TitlesAsync(GetLibrariesPageQuery query) =>
            string.Join(',', (await handler.Handle(query, CancellationToken.None)).Items.Select(l => l.Title));

        (await TitlesAsync(new())).Should().Be("Anime,Films");
        (await TitlesAsync(new() { MediaType = LibraryMediaType.Movie })).Should().Be("Films");
        (await TitlesAsync(new() { Search = "/MNT/anime" })).Should().Be("Anime");
        (await TitlesAsync(new() { IsRemote = true })).Should().BeEmpty();
        (await TitlesAsync(new() { PageNumber = 2, PageSize = 1 })).Should().Be("Films");
    }

    [Test]
    public async Task LibraryGroups_ShouldNameOnlyTheLibrariesTheUserSees_WhenPaged()
    {
        await AddLibrariesAsync();
        var handler = new GetLibraryGroupsPageQueryHandler(_context, _user);

        var all = await handler.Handle(new(), CancellationToken.None);
        var byLibrary = await handler.Handle(new() { Search = "anim" }, CancellationToken.None);
        var byHidden = await handler.Handle(new() { Search = "secret" }, CancellationToken.None);

        all.TotalCount.Should().Be(2);
        all.Items.Single(g => g.Title == "Cinema").Libraries!.Select(l => l.Title).Should().Equal("Films");
        byLibrary.Items.Should().ContainSingle().Which.Title.Should().Be("Shows");
        byHidden.Items.Should().BeEmpty();
    }

    [Test]
    public async Task NotificationRules_ShouldBeFiltered_WhenPaged()
    {
        _context.NotificationRules.AddRange(
            new NotificationRule { Name = "New movies", IsEnabled = true, ProviderConfig = "{}" },
            new NotificationRule { Name = "Errors", IsEnabled = false, ProviderConfig = "{}" });
        await _context.SaveChangesAsync();
        var handler = new GetNotificationRulesPageQueryHandler(_context);

        (await handler.Handle(new(), CancellationToken.None)).Items.Select(r => r.Name).Should().Equal("Errors", "New movies");
        (await handler.Handle(new() { IsEnabled = true }, CancellationToken.None)).Items.Should().ContainSingle();
        (await handler.Handle(new() { Search = "ERR" }, CancellationToken.None)).Items.Should().ContainSingle();
    }

    [Test]
    public async Task RestrictionProfiles_ShouldTellTheUsedOnes_WhenPaged()
    {
        _context.ContentRestrictionProfiles.AddRange(
            new ContentRestrictionProfile { Name = "Kids", Users = [await _context.Users.SingleAsync()] },
            new ContentRestrictionProfile { Name = "Teens", Description = "Over 12" });
        await _context.SaveChangesAsync();
        var handler = new GetContentRestrictionProfilesPageQueryHandler(_context);

        (await handler.Handle(new() { InUse = true }, CancellationToken.None)).Items.Single().Name.Should().Be("Kids");
        (await handler.Handle(new() { InUse = false }, CancellationToken.None)).Items.Single().Name.Should().Be("Teens");
        (await handler.Handle(new() { Search = "over" }, CancellationToken.None)).Items.Single().Name.Should().Be("Teens");
    }

    [Test]
    public async Task ScrobblerAccounts_ShouldStayThoseOfTheUser_WhenPaged()
    {
        var other = new User { Id = Guid.NewGuid() };
        _context.Users.Add(other);
        _context.UserScrobblerAccounts.AddRange(
            new UserScrobblerAccount { UserId = _userId, Provider = ScrobblerProvider.LastFm, ConfigJson = "a" },
            new UserScrobblerAccount { UserId = _userId, Provider = ScrobblerProvider.Webhook, ConfigJson = "b", DisplayName = "Home", IsEnabled = false },
            new UserScrobblerAccount { UserId = other.Id, Provider = ScrobblerProvider.LastFm, ConfigJson = "c" });
        await _context.SaveChangesAsync();
        var protector = Substitute.For<IScrobbleConfigProtector>();
        protector.Unprotect(default!).ReturnsForAnyArgs(_ => throw new InvalidOperationException());
        var handler = new GetUserScrobblerAccountsPageQueryHandler(_context, _user, protector);

        (await handler.Handle(new(), CancellationToken.None)).TotalCount.Should().Be(2);
        (await handler.Handle(new() { Search = "last.fm" }, CancellationToken.None)).Items.Should().ContainSingle();
        (await handler.Handle(new() { IsEnabled = false }, CancellationToken.None)).Items.Single().DisplayName.Should().Be("Home");
    }

    private async Task AddLibrariesAsync()
    {
        var cinema = new LibraryGroup { Title = "Cinema", MediaType = LibraryMediaType.Movie };
        var shows = new LibraryGroup { Title = "Shows", MediaType = LibraryMediaType.Serie };
        var hidden = NewLibrary("Secret", LibraryMediaType.Movie, cinema);
        _context.Libraries.AddRange(
            NewLibrary("Films", LibraryMediaType.Movie, cinema), hidden, NewLibrary("Anime", LibraryMediaType.Serie, shows));
        _context.UserLibraryExclusions.Add(new UserLibraryExclusion { UserId = _userId, LibraryId = hidden.Id, IsAdminExcluded = true });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
    }

    private static Library NewLibrary(string title, LibraryMediaType type, LibraryGroup group) => new()
    {
        Id = Guid.NewGuid(),
        Title = title,
        MediaType = type,
        RootPath = $"/mnt/{title.ToLowerInvariant()}",
        MetadataProviderName = "tmdb",
        MetadataLanguage = "fr",
        MetadataFallbackLanguage = "en",
        LibraryGroupId = group.Id,
        LibraryGroup = group
    };
}
