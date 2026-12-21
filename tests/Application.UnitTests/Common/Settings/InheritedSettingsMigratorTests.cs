using System.Text.Json;
using System.Text.Json.Nodes;
using K7.Server.Application.Common.Settings;
using K7.Server.Domain.Entities.Settings;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Settings;
using K7.Server.Infrastructure.Database.Context.Data;
using K7.Server.Infrastructure.Database.Context.Services;
using K7.Shared.Dtos;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Common.Settings;

[TestFixture]
public class InheritedSettingsMigratorTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private MemoryCache _cache = null!;
    private ServerSettingsService _serverSettings = null!;
    private InheritedSettingsService _inherited = null!;

    [SetUp]
    public void SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _context = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
        _context.Users.Add(new User { Id = _userId, DisplayName = "member" });
        _context.SaveChanges();
        _cache = new MemoryCache(new MemoryCacheOptions());
        _serverSettings = new ServerSettingsService(_context, _cache);
        _inherited = new InheritedSettingsService(
            new UserSettingsService(_context, _cache),
            new SharedProfileSettingsService(_context, _cache),
            _serverSettings);
    }

    [TearDown]
    public void TearDown()
    {
        _cache.Dispose();
        _context.Dispose();
        _connection.Dispose();
    }

    [Test]
    public async Task Migrate_ShouldKeepOnlyDifferences_WhenACompleteCopyIsStored()
    {
        await SetServerAsync(ServerSettingKeys.VideoPlayerSettings, new VideoPlayerSettingsDto { SkipForwardSeconds = 30 });
        AddUser(UserSettingKeys.VideoPlayerSettings.Name, new VideoPlayerSettingsDto { SkipForwardSeconds = 30, SkipBackSeconds = 15 });

        await MigrateAsync();

        Stored(UserSettingKeys.VideoPlayerSettings.Name)!.Select(p => p.Key)
            .Should().Equal(nameof(VideoPlayerSettingsDto.SkipBackSeconds));
        var effective = await _inherited.GetEffectiveAsync(InheritedSettingsSections.VideoPlayer, new SettingsScope(_userId));
        effective.SkipForwardSeconds.Should().Be(30);
        effective.SkipBackSeconds.Should().Be(15);
    }

    [Test]
    public async Task Migrate_ShouldRemoveRow_WhenTheCopyEqualsTheServer()
    {
        AddUser(UserSettingKeys.AudioPlayerSettings.Name, new AudioPlayerSettingsDto());

        await MigrateAsync();

        Stored(UserSettingKeys.AudioPlayerSettings.Name).Should().BeNull();
    }

    [Test]
    public async Task Migrate_ShouldKeepWhatTheAccountSees_WhenALibraryHasItsOwnDefault()
    {
        var libraryId = Guid.NewGuid();
        await SetServerAsync(ServerSettingKeys.TrackSelectionPreferences, new TrackSelectionPreferencesDto());
        await SetServerAsync(
            InheritedSettingsSections.TrackSelection.ServerKeyFor(libraryId),
            new TrackSelectionPreferencesDto { PreferredAudioLanguage = "ja" });
        AddUser(UserSettingKeys.TrackSelectionPreferences.Name, new TrackSelectionPreferencesDto());

        await MigrateAsync();

        // The copy said "fr" for every library, this one included.
        var effective = await _inherited.GetEffectiveAsync(
            InheritedSettingsSections.TrackSelection, new SettingsScope(_userId, LibraryId: libraryId));
        effective.PreferredAudioLanguage.Should().Be("fr");
    }

    [Test]
    public async Task Migrate_ShouldRunOnce_SoLaterChoicesEqualToTheServerStay()
    {
        await MigrateAsync();
        AddUser(UserSettingKeys.VideoPlaybackPolicy.Name, new VideoPlaybackPolicySettingsDto());

        await MigrateAsync();

        Stored(UserSettingKeys.VideoPlaybackPolicy.Name).Should().NotBeNull();
    }

    [Test]
    public async Task Migrate_ShouldLeaveRowAlone_WhenItCannotBeRead()
    {
        _context.UserSettings.Add(new UserSetting
        {
            UserId = _userId,
            Key = UserSettingKeys.VideoPlayerSettings.Name,
            Value = JsonSerializer.Serialize("{broken")
        });
        await _context.SaveChangesAsync();

        await MigrateAsync();

        _context.UserSettings.AsNoTracking().Single().Value.Should().Be(JsonSerializer.Serialize("{broken"));
    }

    private Task MigrateAsync() =>
        new InheritedSettingsMigrator(_context, _serverSettings, NullLogger<InheritedSettingsMigrator>.Instance)
            .MigrateAsync();

    private Task SetServerAsync<T>(SettingKey<string> key, T settings) =>
        _serverSettings.SetAsync(key, JsonSerializer.Serialize(settings));

    private void AddUser<T>(string key, T settings)
    {
        _context.UserSettings.Add(new UserSetting
        {
            UserId = _userId,
            Key = key,
            Value = JsonSerializer.Serialize(JsonSerializer.Serialize(settings))
        });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    private JsonObject? Stored(string key)
    {
        var row = _context.UserSettings.AsNoTracking().SingleOrDefault(s => s.Key == key);
        return row is null ? null : JsonNode.Parse(JsonSerializer.Deserialize<string>(row.Value)!)!.AsObject();
    }
}
