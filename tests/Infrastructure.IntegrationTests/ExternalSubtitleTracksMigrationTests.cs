using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Metadatas.Files;
using K7.Server.Domain.Entities.Metadatas.Files.Tracks;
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
/// The subtitle tracks stored before the migration get a <see cref="SubtitleFileTrack.Source"/>
/// column they never had a value for. Left null, EF could not load any of them.
/// </summary>
[TestFixture]
public class ExternalSubtitleTracksMigrationTests
{
    private const string MigrationName = "AddExternalSubtitleTracks";

    [Test]
    public async Task Up_ShouldKeepExistingSubtitleTracksReadableAsEmbedded_OnPostgres()
    {
        var database = await TestDatabaseFactory.CreateAsync();
        try
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(database.GetConnectionString(), x => x.MigrationsAssembly(DatabaseProvider.Postgres.Assembly))
                .UseOpenIddict()
                .Options;

            await AssertExistingTracksSurviveTheMigrationAsync(options);
        }
        finally
        {
            await database.DisposeAsync();
        }
    }

    [Test]
    public async Task Up_ShouldKeepExistingSubtitleTracksReadableAsEmbedded_OnSqlite()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"k7-migration-{Guid.NewGuid():N}.db");
        try
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlite($"Data Source={databasePath}", x => x.MigrationsAssembly(DatabaseProvider.Sqlite.Assembly))
                .AddInterceptors(new SqliteFoldDiacriticsInterceptor())
                .UseOpenIddict()
                .Options;

            await AssertExistingTracksSurviveTheMigrationAsync(options);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(databasePath))
                File.Delete(databasePath);
        }
    }

    private static async Task AssertExistingTracksSurviveTheMigrationAsync(DbContextOptions<ApplicationDbContext> options)
    {
        var metadataId = Guid.NewGuid();

        await using (var context = new ApplicationDbContext(options))
        {
            await context.Database.MigrateAsync();
            await SeedVideoWithSubtitleTrackAsync(context, metadataId);

            // Back to the schema the track would have been stored with, then forward again:
            // the row goes through the migration as an existing one.
            var migrations = context.Database.GetMigrations().ToList();
            var index = migrations.FindIndex(id => id.EndsWith("_" + MigrationName, StringComparison.Ordinal));
            index.Should().BeGreaterThan(0);

            var migrator = context.GetService<IMigrator>();
            await migrator.MigrateAsync(migrations[index - 1]);
            (await context.Database.GetAppliedMigrationsAsync()).Should().NotContain(migrations[index]);

            await migrator.MigrateAsync();
        }

        await using var verifyContext = new ApplicationDbContext(options);
        var track = await verifyContext.FileTracks
            .AsNoTracking()
            .OfType<SubtitleFileTrack>()
            .SingleAsync(t => t.VideoFileMetadataId == metadataId);

        track.Index.Should().Be(2);
        track.Source.Should().Be(SubtitleTrackSource.Embedded);
        track.ExternalPath.Should().BeNull();
        track.IsExternal.Should().BeFalse();
    }

    private static async Task SeedVideoWithSubtitleTrackAsync(ApplicationDbContext context, Guid metadataId)
    {
        var groupId = Guid.NewGuid();
        var libraryId = Guid.NewGuid();
        context.LibraryGroups.Add(new LibraryGroup { Id = groupId, Title = "Movies", MediaType = LibraryMediaType.Movie });
        context.Libraries.Add(new Library
        {
            Id = libraryId,
            LibraryGroupId = groupId,
            Title = "Movies",
            MediaType = LibraryMediaType.Movie,
            RootPath = "/media",
            MetadataProviderName = "tmdb",
            MetadataLanguage = "fr",
            MetadataFallbackLanguage = "en"
        });
        context.IndexedFiles.Add(new IndexedFile
        {
            Id = Guid.NewGuid(),
            LibraryId = libraryId,
            Name = "Movie (2020)",
            Extension = ".mkv",
            Path = "/media/Movie (2020).mkv",
            Hash = 1,
            Size = 1,
            FileMetadata = new VideoFileMetadata
            {
                Id = metadataId,
                Container = "matroska",
                VideoBitrate = 5_000_000,
                VideoResolution = VideoResolutionIdentifier._1080p,
                Duration = TimeSpan.FromHours(2),
                SubtitleTracks =
                [
                    new SubtitleFileTrack { Index = 2, Codec = "subrip", Language = "en", IsTextBased = true }
                ]
            }
        });
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
    }
}
