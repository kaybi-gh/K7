using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Admin.Queries.GetDiskUsage;
using K7.Server.Application.Services;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.Database.Context.Data;
using K7.Shared.Dtos;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.UnitTests.Features.Admin.Queries;

[TestFixture]
public class GetDiskUsageQueryHandlerTests
{
    private static readonly ServerDisk System = new(null, "/dev/sda1", 1000, 400, true);
    private static readonly ServerDisk Media = new(null, "/dev/sdb1", 9000, 1000, false);

    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private IK7FilesMeter _meter = null!;
    private IDatabaseFileLocator _database = null!;
    private GetDiskUsageQueryHandler _handler = null!;
    private string _root = null!;

    [SetUp]
    public void SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
        _root = Directory.CreateTempSubdirectory("k7-disk-usage").FullName;

        var disks = Substitute.For<IServerDiskMetricsProvider>();
        disks.GetDisks().Returns(new ServerDiskMap([System, Media], path => path.StartsWith(_root, StringComparison.Ordinal) ? Media : System));
        _meter = Substitute.For<IK7FilesMeter>();
        _meter.Latest.Returns((K7FilesMeasure?)null);
        _database = Substitute.For<IDatabaseFileLocator>();
        _database.GetPath().Returns((string?)null);
        _handler = new GetDiskUsageQueryHandler(_context, disks, _meter, _database);
    }

    [TearDown]
    public void TearDown()
    {
        _context.Dispose();
        _connection.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [Test]
    public async Task Handle_ShouldPutEachLibraryOnItsDisk_HeaviestFirst()
    {
        AddLibrary("Movies", 100, 200);
        AddLibrary("Shows", 500);

        var usage = await _handler.Handle(new GetDiskUsageQuery(), CancellationToken.None);

        usage.Disks.Should().HaveCount(2);
        usage.Disks[0].Libraries.Should().BeEmpty();
        usage.Disks[1].Libraries.Select(l => (l.Title, l.FileCount, l.SizeBytes)).Should().Equal(("Shows", 1, 500), ("Movies", 2, 300));
    }

    [Test]
    public async Task Handle_ShouldLeaveOutALibrary_WhenItsFolderIsGone()
    {
        AddLibrary("Movies", 100).RootPath = Path.Combine(_root, "gone");
        AddLibrary("Shows", 100).RootPathAccessible = false;
        await _context.SaveChangesAsync();

        var usage = await _handler.Handle(new GetDiskUsageQuery(), CancellationToken.None);

        usage.Disks.SelectMany(d => d.Libraries).Should().BeEmpty();
    }

    [Test]
    public async Task Handle_ShouldAskForACountAndShowTheFilesOfK7()
    {
        var measuredAt = DateTime.UtcNow;
        _meter.Latest.Returns(new K7FilesMeasure(measuredAt,
        [
            new K7FilesSize(DiskUsageFileKind.Logs, "/data/logs", 5),
            new K7FilesSize(DiskUsageFileKind.Pictures, "/data/metadatas", 50),
            new K7FilesSize(DiskUsageFileKind.Transcoding, "/data/transcoding", 0)
        ]));
        var file = Path.Combine(_root, "k7.db");
        await File.WriteAllBytesAsync(file, new byte[30]);
        await File.WriteAllBytesAsync($"{file}-wal", new byte[7]);
        _database.GetPath().Returns(file);

        var usage = await _handler.Handle(new GetDiskUsageQuery(), CancellationToken.None);

        _meter.Received(1).Start();
        usage.MeasuredAt.Should().Be(measuredAt);
        usage.Disks[0].K7Files.Select(f => (f.Kind, f.SizeBytes)).Should().Equal((DiskUsageFileKind.Pictures, 50), (DiskUsageFileKind.Logs, 5));
        usage.Disks[1].K7Files.Select(f => (f.Kind, f.SizeBytes)).Should().Equal((DiskUsageFileKind.Database, 37));
    }

    private Library AddLibrary(string title, params long[] sizes)
    {
        var group = new LibraryGroup { Id = Guid.NewGuid(), Title = title, MediaType = LibraryMediaType.Movie };
        _context.LibraryGroups.Add(group);
        var library = new Library
        {
            Id = Guid.NewGuid(),
            LibraryGroupId = group.Id,
            Title = title,
            MediaType = LibraryMediaType.Movie,
            RootPath = _root,
            MetadataProviderName = "tmdb",
            MetadataLanguage = "en",
            MetadataFallbackLanguage = "en"
        };
        _context.Libraries.Add(library);
        foreach (var size in sizes)
        {
            var name = Guid.NewGuid().ToString("N");
            _context.IndexedFiles.Add(new IndexedFile
            {
                Id = Guid.NewGuid(),
                LibraryId = library.Id,
                Name = name,
                Extension = ".mkv",
                Path = Path.Combine(_root, name),
                Hash = 1u,
                Size = size
            });
        }

        _context.SaveChanges();
        return library;
    }
}
