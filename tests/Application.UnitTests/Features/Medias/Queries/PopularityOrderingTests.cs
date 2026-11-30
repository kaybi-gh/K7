using K7.Server.Application.Features.Medias.Queries.Common;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Ratings;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.Database.Context.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.UnitTests.Features.Medias.Queries;

[TestFixture]
public class PopularityOrderingTests
{
    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;

    [SetUp]
    public void SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(_connection)
            .Options;
        _context = new ApplicationDbContext(options);
        _context.Database.EnsureCreated();
    }

    [TearDown]
    public void TearDown()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    [Test]
    public async Task ApplyPopularityOrder_ShouldRankByVoteCount_WhenDescending()
    {
        var quiet = Movie("Quiet", voteCount: 3, score: 9);
        var popular = Movie("Popular", voteCount: 400, score: 6);
        var unrated = new Movie { Id = Guid.NewGuid(), Title = "Unrated", SortTitle = "Unrated" };
        _context.Medias.AddRange(quiet, popular, unrated);
        await _context.SaveChangesAsync();

        var providers = new HashSet<MetadataProvider> { MetadataProvider.TMDb };
        var ratings = _context.Ratings.OfType<MetadataProviderRating>().AsNoTracking();
        var titles = await MediaOrderingHelper
            .ApplyPopularityOrder(_context.Medias.AsNoTracking(), null, descending: true, providers, ratings)
            .Select(media => media.Title)
            .ToListAsync();

        titles.Should().ContainInOrder("Popular", "Quiet", "Unrated");
    }

    private static Movie Movie(string title, int voteCount, double score)
    {
        var movie = new Movie { Id = Guid.NewGuid(), Title = title, SortTitle = title };
        movie.Ratings.Add(new MetadataProviderRating
        {
            MetadataProvider = MetadataProvider.TMDb,
            Value = score,
            MinimumValue = 0,
            MaximumValue = 10,
            RatingCount = voteCount
        });
        return movie;
    }
}
