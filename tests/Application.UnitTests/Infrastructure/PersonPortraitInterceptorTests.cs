using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Metadatas;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;
using K7.Server.Infrastructure.Database.Context.Data;
using K7.Server.Infrastructure.Database.Context.Data.Interceptors;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Infrastructure;

/// <summary>Two tasks that meet the same person each give them a portrait.</summary>
[TestFixture]
public class PersonPortraitInterceptorTests
{
    private SqliteConnection _connection = null!;
    private DbContextOptions<ApplicationDbContext> _options = null!;

    [SetUp]
    public void SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(_connection)
            .AddInterceptors(new PersonPortraitInterceptor(NullLogger<PersonPortraitInterceptor>.Instance))
            .Options;

        using var setup = new ApplicationDbContext(_options);
        setup.Database.EnsureCreated();
    }

    [TearDown]
    public void TearDown() => _connection.Dispose();

    private static MetadataPicture Portrait(string uri)
    {
        var picture = new MetadataPicture { Type = MetadataPictureType.Portrait, OriginalRemoteUri = new Uri(uri) };
        picture.AddDomainEvent(new MetadataPictureCreatedEvent(picture));
        return picture;
    }

    private async Task<Guid> AddPersonAsync()
    {
        await using var context = new ApplicationDbContext(_options);
        var person = new Person { Name = "Junko Noda" };
        context.Persons.Add(person);
        await context.SaveChangesAsync();
        return person.Id;
    }

    [Test]
    public async Task SaveChanges_ShouldKeepThePortraitAnotherTaskSaved_WhenBothGiveThePersonOne()
    {
        var personId = await AddPersonAsync();

        // The refresh of a series reads the person without a portrait...
        await using var refresh = new ApplicationDbContext(_options);
        var person = await refresh.Persons.Include(p => p.PortraitPicture).SingleAsync(p => p.Id == personId);
        person.PortraitPicture.Should().BeNull();

        // ...while the scan of a movie gives them one.
        await using (var scan = new ApplicationDbContext(_options))
        {
            var same = await scan.Persons.SingleAsync(p => p.Id == personId);
            same.PortraitPicture = Portrait("https://img/movie.jpg");
            await scan.SaveChangesAsync();
        }

        var late = Portrait("https://img/series.jpg");
        person.PortraitPicture = late;

        var act = () => refresh.SaveChangesAsync();

        await act.Should().NotThrowAsync();
        person.PortraitPicture!.OriginalRemoteUri.Should().Be(new Uri("https://img/movie.jpg"));
        late.DomainEvents.Should().BeEmpty();
        await using var check = new ApplicationDbContext(_options);
        (await check.MetadataPictures.CountAsync(p => p.PersonId == personId)).Should().Be(1);
    }

    [Test]
    public async Task SaveChanges_ShouldKeepOnePortrait_WhenOneSaveAddsTwoForThePerson()
    {
        var personId = await AddPersonAsync();

        await using var context = new ApplicationDbContext(_options);
        var person = await context.Persons.SingleAsync(p => p.Id == personId);
        var other = Portrait("https://img/other.jpg");
        other.PersonId = personId;
        context.MetadataPictures.Add(other);
        person.PortraitPicture = Portrait("https://img/kept.jpg");

        await context.SaveChangesAsync();

        await using var check = new ApplicationDbContext(_options);
        var stored = await check.MetadataPictures.Where(p => p.PersonId == personId).ToListAsync();
        stored.Should().ContainSingle().Which.OriginalRemoteUri.Should().Be(new Uri("https://img/kept.jpg"));
    }

    [Test]
    public async Task SaveChanges_ShouldAddThePortrait_WhenThePersonHasNone()
    {
        var personId = await AddPersonAsync();

        await using var context = new ApplicationDbContext(_options);
        var person = await context.Persons.SingleAsync(p => p.Id == personId);
        person.PortraitPicture = Portrait("https://img/first.jpg");
        await context.SaveChangesAsync();

        await using var check = new ApplicationDbContext(_options);
        (await check.MetadataPictures.CountAsync(p => p.PersonId == personId)).Should().Be(1);
    }

    [Test]
    public async Task SaveChanges_ShouldReplaceThePortrait_WhenTheSameSaveDeletesTheOldOne()
    {
        var personId = await AddPersonAsync();
        await using (var first = new ApplicationDbContext(_options))
        {
            var p = await first.Persons.SingleAsync(x => x.Id == personId);
            p.PortraitPicture = Portrait("https://img/old.jpg");
            await first.SaveChangesAsync();
        }

        await using var context = new ApplicationDbContext(_options);
        var person = await context.Persons.Include(p => p.PortraitPicture).SingleAsync(p => p.Id == personId);
        context.MetadataPictures.Remove(person.PortraitPicture!);
        person.PortraitPicture = Portrait("https://img/new.jpg");
        await context.SaveChangesAsync();

        await using var check = new ApplicationDbContext(_options);
        var stored = await check.MetadataPictures.Where(p => p.PersonId == personId).ToListAsync();
        stored.Should().ContainSingle().Which.OriginalRemoteUri.Should().Be(new Uri("https://img/new.jpg"));
    }
}
