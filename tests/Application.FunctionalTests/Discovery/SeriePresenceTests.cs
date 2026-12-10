using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.Database.Context.Data;
using K7.Tests.Helpers.Fixtures;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Server.Application.FunctionalTests.Discovery;

/// <summary>
/// Discover against Postgres: a series the server has with files on some of its episodes only,
/// built as a library of Sonarr folders leaves it.
/// </summary>
public class SeriePresenceTests : DatabaseFixture
{
    private const string Show = "456";

    [Test]
    public async Task Resolve_ShouldFindTheSeries_WhenOnlyEpisodesOfItsLastSeasonsHaveFiles()
    {
        var (userId, serieId) = await SeedAsync();

        var context = Scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var matches = await ExternalCatalogMatcher.FindAsync(context, "tmdb", [Show]);
        matches.Should().ContainSingle(m => m.MediaType == MediaType.Serie && m.MediaId == serieId);

        var resolver = Scope.ServiceProvider.GetRequiredService<ExternalTitleStateResolver>();
        var key = new ExternalTitleKey(MediaType.Serie, Show);
        var states = await resolver.ResolveAsync("tmdb", [key], userId, null);

        states.IsInCatalog(key).Should().BeTrue();
        states.GetAccessibleMediaId(key).Should().Be(serieId);
    }

    private static async Task<(Guid UserId, Guid SerieId)> SeedAsync()
    {
        var context = Scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var userId = Guid.NewGuid();
        context.Users.Add(new User { Id = userId, IdentityUserId = "viewer", DisplayName = "viewer" });

        var groupId = Guid.NewGuid();
        var libraryId = Guid.NewGuid();
        context.LibraryGroups.Add(new LibraryGroup { Id = groupId, Title = "Series", MediaType = LibraryMediaType.Serie });
        context.Libraries.Add(new Library
        {
            Id = libraryId,
            LibraryGroupId = groupId,
            MediaType = LibraryMediaType.Serie,
            Title = "Series",
            RootPath = "/series",
            MetadataProviderName = "tmdb",
            MetadataLanguage = "fr",
            MetadataFallbackLanguage = "en",
            RealtimeMonitorEnabled = false
        });

        var serie = new Serie { Id = Guid.NewGuid(), Title = "The Simpsons" };
        serie.ExternalIds.Add(new ExternalId { Id = Guid.NewGuid(), ProviderName = "tmdb", Value = Show });
        serie.ExternalIds.Add(new ExternalId { Id = Guid.NewGuid(), ProviderName = "tvdb", Value = "71663" });
        serie.ExternalIds.Add(new ExternalId { Id = Guid.NewGuid(), ProviderName = "imdb", Value = "tt0096697" });
        context.Medias.Add(serie);

        var hash = 0u;
        foreach (var (number, episodes, withFiles) in new[] { (1, 3, false), (34, 3, true), (35, 2, true) })
        {
            var season = new SerieSeason { Id = Guid.NewGuid(), SerieId = serie.Id, Title = $"Season {number}", SeasonNumber = number };
            context.Medias.Add(season);
            for (var i = 1; i <= episodes; i++)
            {
                var episode = new SerieEpisode
                {
                    Id = Guid.NewGuid(),
                    SerieId = serie.Id,
                    SeasonId = season.Id,
                    Title = $"Episode {i}",
                    EpisodeNumber = i
                };
                episode.ExternalIds.Add(new ExternalId { Id = Guid.NewGuid(), ProviderName = "tmdb", Value = $"{number}{i:00}" });
                context.Medias.Add(episode);
                if (!withFiles)
                    continue;

                hash++;
                context.IndexedFiles.Add(new IndexedFile
                {
                    Id = Guid.NewGuid(),
                    LibraryId = libraryId,
                    MediaId = episode.Id,
                    Name = $"S{number:00}E{i:00}",
                    Extension = ".mkv",
                    Path = $"/series/The Simpsons/Season {number}/S{number:00}E{i:00}.mkv",
                    Hash = hash,
                    Size = 1000
                });
            }
        }

        await context.SaveChangesAsync();

        // The rows the scan writes: the series, its seasons and its episodes in the library.
        await Scope.ServiceProvider.GetRequiredService<IMediaLibraryAvailabilityService>().RebuildAllAsync();
        return (userId, serie.Id);
    }
}
