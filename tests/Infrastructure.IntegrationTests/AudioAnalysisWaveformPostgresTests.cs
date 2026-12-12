using K7.Server.Domain.Entities.Medias;
using K7.Server.Infrastructure.Database.Context.Data;
using K7.Tests.Helpers.Databases;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Infrastructure.IntegrationTests;

[TestFixture]
public class AudioAnalysisWaveformPostgresTests
{
    private ITestDatabase _database = null!;

    [OneTimeSetUp]
    public async Task OneTimeSetUp()
    {
        _database = await TestDatabaseFactory.CreateAsync();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown()
    {
        await _database.DisposeAsync();
    }

    [SetUp]
    public async Task SetUp()
    {
        await _database.ResetAsync();
    }

    [Test]
    public async Task SaveChangesAsync_ShouldStoreWaveformPeaksAsJsonArray_WhenPeaksAreSet()
    {
        var analysisId = await AddAnalysisAsync([0.25f, 0.5f, 1f]);

        await using var context = CreateContext();
        var stored = await context.Database
            .SqlQuery<string>($"""SELECT jsonb_typeof("WaveformPeaks") AS "Value" FROM "AudioAnalysis" WHERE "Id" = {analysisId}""")
            .SingleAsync();
        var analysis = await context.AudioAnalysis.AsNoTracking().SingleAsync(a => a.Id == analysisId);

        stored.Should().Be("array");
        analysis.WaveformPeaks.Should().Equal(0.25f, 0.5f, 1f);
    }

    [Test]
    public async Task Query_ShouldReadWaveformPeaks_WhenRowWasWrittenAsJsonText()
    {
        var analysisId = await AddAnalysisAsync(null);

        await using var context = CreateContext();
        await context.Database.ExecuteSqlAsync(
            $"""UPDATE "AudioAnalysis" SET "WaveformPeaks" = '[0.125, 0.75, 0]'::jsonb WHERE "Id" = {analysisId}""");
        var analysis = await context.AudioAnalysis.AsNoTracking().SingleAsync(a => a.Id == analysisId);

        analysis.WaveformPeaks.Should().Equal(0.125f, 0.75f, 0f);
    }

    private async Task<Guid> AddAnalysisAsync(float[]? peaks)
    {
        var albumId = Guid.NewGuid();
        var trackId = Guid.NewGuid();
        var analysisId = Guid.NewGuid();

        await using var context = CreateContext();
        context.Medias.Add(new MusicAlbum { Id = albumId, Title = "Integration Album" });
        context.Medias.Add(new MusicTrack { Id = trackId, AlbumId = albumId, Title = "Integration Track" });
        context.AudioAnalysis.Add(new AudioAnalysis
        {
            Id = analysisId,
            MusicTrackId = trackId,
            WaveformPeaks = peaks
        });
        await context.SaveChangesAsync();
        return analysisId;
    }

    private ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(_database.GetConnectionString())
            .Options;

        return new ApplicationDbContext(options);
    }
}
