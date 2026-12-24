using K7.Server.Domain.Entities.Devices;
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
/// The accounts that exist start with the date of their most recent device.
/// </summary>
[TestFixture]
public class UserLastSeenMigrationTests
{
    private const string MigrationName = "AddAppVersionAndUserLastSeen";

    [Test]
    public async Task Up_ShouldUseTheMostRecentDevice_OnPostgres()
    {
        var database = await TestDatabaseFactory.CreateAsync();
        try
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(database.GetConnectionString(), x => x.MigrationsAssembly(DatabaseProvider.Postgres.Assembly))
                .UseOpenIddict()
                .Options;

            await AssertLastSeenComesFromDevicesAsync(options);
        }
        finally
        {
            await database.DisposeAsync();
        }
    }

    [Test]
    public async Task Up_ShouldUseTheMostRecentDevice_OnSqlite()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"k7-migration-{Guid.NewGuid():N}.db");
        try
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlite($"Data Source={databasePath}", x => x.MigrationsAssembly(DatabaseProvider.Sqlite.Assembly))
                .AddInterceptors(new SqliteFoldDiacriticsInterceptor())
                .UseOpenIddict()
                .Options;

            await AssertLastSeenComesFromDevicesAsync(options);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(databasePath))
                File.Delete(databasePath);
        }
    }

    private static async Task AssertLastSeenComesFromDevicesAsync(DbContextOptions<ApplicationDbContext> options)
    {
        var userId = Guid.NewGuid();
        var aloneId = Guid.NewGuid();
        var recent = new DateTimeOffset(2026, 5, 1, 10, 0, 0, TimeSpan.Zero);

        await using (var context = new ApplicationDbContext(options))
        {
            await context.Database.MigrateAsync();
            var user = new User { Id = userId, IdentityUserId = "ident" };
            context.Users.AddRange(user, new User { Id = aloneId, IdentityUserId = "alone" });
            foreach (var seen in new[] { recent.AddDays(-9), recent, recent.AddDays(-2) })
            {
                var device = new Device { Id = Guid.NewGuid(), DeviceName = "device", ClientType = ClientType.Web, LastSeen = seen };
                device.Users.Add(user);
                context.Devices.Add(device);
            }

            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var migrations = context.Database.GetMigrations().ToList();
            var index = migrations.FindIndex(id => id.EndsWith("_" + MigrationName, StringComparison.Ordinal));
            index.Should().BeGreaterThan(0);

            var migrator = context.GetService<IMigrator>();
            await migrator.MigrateAsync(migrations[index - 1]);
            await migrator.MigrateAsync();
        }

        await using var verifyContext = new ApplicationDbContext(options);
        var users = await verifyContext.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.LastSeen);
        users[userId].Should().Be(recent);
        users[aloneId].Should().BeNull();
    }
}
