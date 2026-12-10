using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.Database.Context;
using K7.Server.Infrastructure.Database.Context.Data;
using K7.Server.Infrastructure.Database.Context.Data.Interceptors;
using K7.Tests.Helpers.Databases;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace K7.Server.Infrastructure.IntegrationTests;

/// <summary>
/// The requests made before several accounts could share one get their author as the first
/// account waiting for them. The albums an artist request brought get no row of their own.
/// </summary>
[TestFixture]
public class MediaRequestParticipantsMigrationTests
{
    private const string MigrationName = "AddMediaRequestParticipants";

    [Test]
    public async Task Up_ShouldMakeTheAuthorOfEachRequestItsFirstParticipant_OnPostgres()
    {
        var database = await TestDatabaseFactory.CreateAsync();
        try
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(database.GetConnectionString(), x => x.MigrationsAssembly(DatabaseProvider.Postgres.Assembly))
                .UseOpenIddict()
                .Options;

            await AssertAuthorsBecomeParticipantsAsync(options);
        }
        finally
        {
            await database.DisposeAsync();
        }
    }

    [Test]
    public async Task Up_ShouldMakeTheAuthorOfEachRequestItsFirstParticipant_OnSqlite()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"k7-migration-{Guid.NewGuid():N}.db");
        try
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlite($"Data Source={databasePath}", x => x.MigrationsAssembly(DatabaseProvider.Sqlite.Assembly))
                .AddInterceptors(new SqliteFoldDiacriticsInterceptor())
                .UseOpenIddict()
                .Options;

            await AssertAuthorsBecomeParticipantsAsync(options);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(databasePath))
                File.Delete(databasePath);
        }
    }

    private static async Task AssertAuthorsBecomeParticipantsAsync(DbContextOptions<ApplicationDbContext> options)
    {
        var userId = Guid.NewGuid();
        var requestId = Guid.NewGuid();
        var albumId = Guid.NewGuid();
        var requestedAt = new DateTimeOffset(2026, 5, 1, 10, 0, 0, TimeSpan.Zero);

        await using (var context = new ApplicationDbContext(options))
        {
            await context.Database.MigrateAsync();
            context.Users.Add(new User { Id = userId, IdentityUserId = "ident", DisplayName = "author" });
            context.MediaRequests.Add(Request(requestId, userId, MediaType.MusicArtist, "artist", requestedAt, parentId: null));
            context.MediaRequests.Add(Request(albumId, userId, MediaType.MusicAlbum, "album", requestedAt, parentId: requestId));
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            // Back to the schema the requests were stored with, then forward again: the rows go
            // through the migration as existing ones.
            var migrations = context.Database.GetMigrations().ToList();
            var index = migrations.FindIndex(id => id.EndsWith("_" + MigrationName, StringComparison.Ordinal));
            index.Should().BeGreaterThan(0);

            var migrator = context.GetService<IMigrator>();
            await migrator.MigrateAsync(migrations[index - 1]);
            await migrator.MigrateAsync();
        }

        await using var verifyContext = new ApplicationDbContext(options);
        var participants = await verifyContext.MediaRequestParticipants.AsNoTracking().ToListAsync();
        var participant = participants.Should().ContainSingle().Subject;
        participant.RequestId.Should().Be(requestId);
        participant.UserId.Should().Be(userId);
        participant.JoinedAt.Should().Be(requestedAt);
    }

    private static MediaRequest Request(
        Guid id, Guid userId, MediaType mediaType, string externalId, DateTimeOffset requestedAt, Guid? parentId) => new()
        {
            Id = id,
            UserId = userId,
            MediaType = mediaType,
            ProviderName = "musicbrainz",
            ExternalId = externalId,
            Title = externalId,
            Status = parentId is null ? MediaRequestStatus.Pending : MediaRequestStatus.Approved,
            RequestedAt = requestedAt,
            ParentRequestId = parentId
        };
}
