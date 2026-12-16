using System.Net;
using System.Text;
using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Models;
using K7.Server.Domain.Settings;
using K7.Server.Infrastructure.Database.Context.Data;
using K7.Server.Infrastructure.ExternalServices;
using K7.Shared.Dtos;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.UnitTests.Infrastructure.ExternalServices;

[TestFixture]
public class MusicIntelligenceAnalysisSchedulerTests
{
    private static readonly DateTimeOffset Origin = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private ServiceProvider _services = null!;
    private AudioMuseHandler _audioMuse = null!;
    private MemorySettings _settings = null!;
    private ManualTimeProvider _time = null!;
    private MusicIntelligenceAnalysisScheduler _scheduler = null!;
    private Library _library = null!;

    [SetUp]
    public void SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(_connection)
            .Options);
        _context.Database.EnsureCreated();

        var groupId = Guid.NewGuid();
        _context.LibraryGroups.Add(new LibraryGroup { Id = groupId, Title = "Music", MediaType = LibraryMediaType.Music });
        _library = new Library
        {
            Id = Guid.NewGuid(),
            LibraryGroupId = groupId,
            Title = "Music",
            MediaType = LibraryMediaType.Music,
            RootPath = "/music",
            MetadataProviderName = "musicbrainz",
            MetadataLanguage = "en",
            MetadataFallbackLanguage = "en"
        };
        _context.Libraries.Add(_library);
        _context.SaveChanges();

        _time = new ManualTimeProvider(Origin.AddDays(10));
        _settings = new MemorySettings();
        _settings.SetMusicIntelligence(new MusicIntelligenceSettingsDto
        {
            Enabled = true,
            BaseUrl = "http://audiomuse.local:8000",
            AutoAnalysisEnabled = true,
            AutoAnalysisDelayMinutes = 10
        });
        _audioMuse = new AudioMuseHandler();

        var services = new ServiceCollection();
        services.AddSingleton<IServerSettingsService>(_settings);
        services.AddSingleton<IApplicationDbContext>(_context);
        services.AddSingleton(new AudioMuseMusicIntelligenceAdapter(
            new HttpClient(_audioMuse),
            _settings,
            Substitute.For<ILogger<AudioMuseMusicIntelligenceAdapter>>()));
        _services = services.BuildServiceProvider();

        _scheduler = new MusicIntelligenceAnalysisScheduler(
            _services.GetRequiredService<IServiceScopeFactory>(),
            _time,
            Substitute.For<ILogger<MusicIntelligenceAnalysisScheduler>>());
    }

    [TearDown]
    public void TearDown()
    {
        _scheduler.Dispose();
        _services.Dispose();
        _audioMuse.Dispose();
        _context.Dispose();
        _connection.Dispose();
    }

    [Test]
    public async Task RunOnceAsync_ShouldAnalyseChangedAlbums_WhenDelayHasPassed()
    {
        _settings.Values[ServerSettingKeys.AudioMuseLastAnalysis.Name] = Origin.AddDays(5);
        await AddAlbumAsync("Untouched", Origin);
        await AddAlbumAsync("New", Origin.AddDays(9));

        _scheduler.RequestAnalysis();
        _time.Advance(TimeSpan.FromMinutes(11));
        await _scheduler.RunOnceAsync();

        _audioMuse.StartBodies.Should().ContainSingle()
            .Which.Should().Be("""{"num_recent_albums":1}""");
        _settings.Values[ServerSettingKeys.AudioMuseLastAnalysis.Name].Should().Be(_time.GetUtcNow());
    }

    [Test]
    public async Task RunOnceAsync_ShouldWait_WhenFilesArrivedWithinDelay()
    {
        _settings.Values[ServerSettingKeys.AudioMuseLastAnalysis.Name] = Origin.AddDays(5);
        await AddAlbumAsync("New", Origin.AddDays(9));

        _scheduler.RequestAnalysis();
        _time.Advance(TimeSpan.FromMinutes(5));
        await _scheduler.RunOnceAsync();

        _audioMuse.StartBodies.Should().BeEmpty();
    }

    [Test]
    public async Task RunOnceAsync_ShouldAnalyseWholeLibrary_WhenNoAnalysisWasStartedBefore()
    {
        await AddAlbumAsync("Album", Origin);

        _scheduler.RequestAnalysis();
        _time.Advance(TimeSpan.FromMinutes(11));
        await _scheduler.RunOnceAsync();

        _audioMuse.StartBodies.Should().ContainSingle()
            .Which.Should().Be("""{"num_recent_albums":0}""");
    }

    [Test]
    public async Task RunOnceAsync_ShouldNotCallAudioMuse_WhenNoAlbumChanged()
    {
        _settings.Values[ServerSettingKeys.AudioMuseLastAnalysis.Name] = Origin.AddDays(5);
        await AddAlbumAsync("Untouched", Origin);

        _scheduler.RequestAnalysis();
        _time.Advance(TimeSpan.FromMinutes(11));
        await _scheduler.RunOnceAsync();

        _audioMuse.Paths.Should().BeEmpty();
    }

    [Test]
    public async Task RunOnceAsync_ShouldRetryLater_WhenAudioMuseIsBusy()
    {
        _settings.Values[ServerSettingKeys.AudioMuseLastAnalysis.Name] = Origin.AddDays(5);
        await AddAlbumAsync("New", Origin.AddDays(9));
        _audioMuse.Busy = true;

        _scheduler.RequestAnalysis();
        _time.Advance(TimeSpan.FromMinutes(11));
        await _scheduler.RunOnceAsync();
        _audioMuse.StartBodies.Should().BeEmpty();

        _audioMuse.Busy = false;
        _time.Advance(TimeSpan.FromMinutes(1));
        await _scheduler.RunOnceAsync();
        _audioMuse.StartBodies.Should().BeEmpty();

        _time.Advance(TimeSpan.FromMinutes(5));
        await _scheduler.RunOnceAsync();
        _audioMuse.StartBodies.Should().ContainSingle();
    }

    [Test]
    public async Task RunOnceAsync_ShouldAnalyseWholeLibrary_WhenPeriodicIntervalElapsed()
    {
        _settings.SetMusicIntelligence(new MusicIntelligenceSettingsDto
        {
            Enabled = true,
            BaseUrl = "http://audiomuse.local:8000",
            FullAnalysisIntervalDays = 7
        });
        _settings.Values[ServerSettingKeys.AudioMuseLastFullAnalysis.Name] = _time.GetUtcNow().AddDays(-8);

        await _scheduler.RunOnceAsync();

        _audioMuse.StartBodies.Should().ContainSingle()
            .Which.Should().Be("""{"num_recent_albums":0}""");
        _settings.Values[ServerSettingKeys.AudioMuseLastFullAnalysis.Name].Should().Be(_time.GetUtcNow());
    }

    [Test]
    public void Settings_ShouldTurnAutoAnalysisOn_WhenStoredJsonPredatesIt()
    {
        var settings = JsonSerializer.Deserialize<MusicIntelligenceSettingsDto>(
            """{"Enabled":true,"BaseUrl":"http://audiomuse.local:8000","ApiKey":"","InstantPlaylistEnabled":false}""");

        settings!.AutoAnalysisEnabled.Should().BeTrue();
        settings.AutoAnalysisDelayMinutes.Should().Be(MusicIntelligenceSettingsDto.DefaultAutoAnalysisDelayMinutes);
        settings.FullAnalysisIntervalDays.Should().Be(0);
    }

    [Test]
    public async Task RunOnceAsync_ShouldNotCallAudioMuse_WhenAutoAnalysisIsOff()
    {
        _settings.SetMusicIntelligence(new MusicIntelligenceSettingsDto
        {
            Enabled = true,
            BaseUrl = "http://audiomuse.local:8000",
            AutoAnalysisEnabled = false
        });
        await AddAlbumAsync("New", Origin.AddDays(9));

        _scheduler.RequestAnalysis();
        _time.Advance(TimeSpan.FromMinutes(11));
        await _scheduler.RunOnceAsync();

        _audioMuse.Paths.Should().BeEmpty();
    }

    private async Task AddAlbumAsync(string title, DateTimeOffset created)
    {
        var album = new MusicAlbum { Id = Guid.NewGuid(), Title = title, Created = created, LastModified = created };
        var track = new MusicTrack
        {
            Id = Guid.NewGuid(),
            Title = title,
            TrackNumber = 1,
            AlbumId = album.Id,
            Album = album,
            Created = created,
            LastModified = created
        };
        _context.Medias.Add(album);
        _context.Medias.Add(track);
        _context.MediaLibraryAvailabilities.Add(new MediaLibraryAvailability { MediaId = album.Id, LibraryId = _library.Id });
        _context.IndexedFiles.Add(new IndexedFile
        {
            Id = Guid.NewGuid(),
            LibraryId = _library.Id,
            Path = "/music/" + title + ".flac",
            Name = title + ".flac",
            Extension = ".flac",
            Hash = 1,
            Size = 1,
            MediaId = track.Id,
            Created = created,
            LastModified = created,
            LastWriteTimeUtc = created,
            Identification = new MediaIdentification(title)
        });
        await _context.SaveChangesAsync();
    }

    private sealed class ManualTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }

    private sealed class AudioMuseHandler : HttpMessageHandler
    {
        public bool Busy { get; set; }
        public List<string> Paths { get; } = [];
        public List<string> StartBodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            Paths.Add(path);

            var body = "{}";
            if (path == "/api/active_tasks" && Busy)
                body = """{"task_id":"abc","task_type":"main_clustering"}""";
            else if (path == "/api/analysis/start")
            {
                StartBodies.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
                body = """{"task_id":"def","task_type":"main_analysis","status":"queued"}""";
            }

            return new HttpResponseMessage(path == "/api/analysis/start" ? HttpStatusCode.Accepted : HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };
        }
    }

    private sealed class MemorySettings : IServerSettingsService
    {
        public Dictionary<string, object?> Values { get; } = [];

        public void SetMusicIntelligence(MusicIntelligenceSettingsDto settings) =>
            Values[ServerSettingKeys.AudioMuseAi.Name] = JsonSerializer.Serialize(settings);

        public Task<T?> GetAsync<T>(SettingKey<T> key, CancellationToken cancellationToken = default) =>
            Task.FromResult(Values.TryGetValue(key.Name, out var value) ? (T?)value : key.DefaultValue);

        public Task SetAsync<T>(SettingKey<T> key, T value, CancellationToken cancellationToken = default)
        {
            Values[key.Name] = value;
            return Task.CompletedTask;
        }

        public Task<object?> GetAsync(ISettingKey key, CancellationToken cancellationToken = default) =>
            Task.FromResult(Values.GetValueOrDefault(key.Name));

        public Task SetAsync(ISettingKey key, object value, CancellationToken cancellationToken = default)
        {
            Values[key.Name] = value;
            return Task.CompletedTask;
        }

        public Task RemoveAsync<T>(SettingKey<T> key, CancellationToken cancellationToken = default)
        {
            Values.Remove(key.Name);
            return Task.CompletedTask;
        }
    }
}
