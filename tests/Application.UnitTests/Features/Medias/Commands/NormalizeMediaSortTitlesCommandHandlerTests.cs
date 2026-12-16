using K7.Server.Application.Features.Medias.Commands.NormalizeMediaSortTitles;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Infrastructure.Database.Context.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.Medias.Commands;

[TestFixture]
public class NormalizeMediaSortTitlesCommandHandlerTests
{
    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private NormalizeMediaSortTitlesCommandHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options;
        _context = new ApplicationDbContext(options);
        _context.Database.EnsureCreated();
        _handler = new NormalizeMediaSortTitlesCommandHandler(
            _context,
            NullLogger<NormalizeMediaSortTitlesCommandHandler>.Instance);
    }

    [TearDown]
    public void TearDown()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    [Test]
    public async Task Handle_ShouldNormalizeStoredSortTitles_WhenTheyKeptAccentsOrALowerCaseLetter()
    {
        var accented = await SeedMovieAsync("L'Age de glace", "\u00c2ge de glace, L'");
        var lowerCase = await SeedMovieAsync("Les aventures de Pinocchio", "aventures de Pinocchio, Les");
        var clean = await SeedMovieAsync("Inception", "Inception");

        var normalized = await _handler.Handle(new NormalizeMediaSortTitlesCommand(BatchSize: 2), CancellationToken.None);

        normalized.Should().Be(2);
        (await SortTitleOfAsync(accented)).Should().Be("Age de glace, L'");
        (await SortTitleOfAsync(lowerCase)).Should().Be("Aventures de Pinocchio, Les");
        (await SortTitleOfAsync(clean)).Should().Be("Inception");
    }

    [Test]
    public async Task Handle_ShouldWriteNothing_WhenEverySortTitleIsNormalized()
    {
        await SeedMovieAsync("Evanouis", "Evanouis");

        var normalized = await _handler.Handle(new NormalizeMediaSortTitlesCommand(), CancellationToken.None);

        normalized.Should().Be(0);
    }

    [Test]
    public void SortTitle_ShouldBeStoredNormalized_WhenSetWithAccents()
    {
        var movie = new Movie { SortTitle = "  \u00e9lementaire " };

        movie.SortTitle.Should().Be("Elementaire");
    }

    // Stored as an earlier version left it: ExecuteUpdate skips the normalizing setter.
    private async Task<Guid> SeedMovieAsync(string title, string storedSortTitle)
    {
        var movie = new Movie { Title = title };
        _context.Medias.Add(movie);
        await _context.SaveChangesAsync();
        await _context.Medias
            .Where(m => m.Id == movie.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.SortTitle, storedSortTitle));
        _context.ChangeTracker.Clear();
        return movie.Id;
    }

    private Task<string?> SortTitleOfAsync(Guid id) =>
        _context.Medias.AsNoTracking().Where(m => m.Id == id).Select(m => m.SortTitle).SingleAsync();
}
