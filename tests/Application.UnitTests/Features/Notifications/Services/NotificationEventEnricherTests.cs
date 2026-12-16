using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Notifications.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;
using NSubstitute;

namespace K7.Server.Application.UnitTests.Features.Notifications.Services;

[TestFixture]
public class NotificationEventEnricherTests
{
    [Test]
    public void EnrichWithGlobals_ShouldAddServerAndCurrentFields()
    {
        var server = Substitute.For<INotificationServerInfo>();
        server.Name.Returns("K7 Home");
        server.Url.Returns("https://k7.example");
        server.Version.Returns("1.2.3");
        var context = Substitute.For<IApplicationDbContext>();
        var enricher = new NotificationEventEnricher(context, server);

        var data = enricher.EnrichWithGlobals(new Dictionary<string, object?> { ["Custom"] = "x" });

        data["Custom"].Should().Be("x");
        data["Server.Name"].Should().Be("K7 Home");
        data["Server.Url"].Should().Be("https://k7.example");
        data["Server.Version"].Should().Be("1.2.3");
        data.Should().ContainKey("Current.Timestamp");
        data.Should().ContainKey("Current.UnixTime");
    }

    [Test]
    public async Task EnrichAsync_ShouldApplyUserCreatedAliases()
    {
        var server = Substitute.For<INotificationServerInfo>();
        server.Name.Returns("K7");
        server.Url.Returns("https://k7.example");
        server.Version.Returns("1.0.0");
        var context = Substitute.For<IApplicationDbContext>();
        var enricher = new NotificationEventEnricher(context, server);
        var userId = Guid.NewGuid();
        var domainEvent = new UserCreatedEvent(userId, "alice", "a@b.c", "User", UserCreationOrigin.Admin);

        var data = await enricher.EnrichAsync(domainEvent, new Dictionary<string, object?>());

        data["User.Name"].Should().Be("alice");
        data["User.Id"].Should().Be(userId.ToString());
        data["User.Email"].Should().Be("a@b.c");
        data["User.Role"].Should().Be("User");
        data["User.Origin"].Should().Be("Admin");
        data["Origin"].Should().Be("Admin");
    }

    [Test]
    public async Task EnrichAsync_ShouldApplyUserDeletedAliases_WithoutOrigin()
    {
        var server = Substitute.For<INotificationServerInfo>();
        server.Name.Returns("K7");
        server.Url.Returns("https://k7.example");
        server.Version.Returns("1.0.0");
        var context = Substitute.For<IApplicationDbContext>();
        var enricher = new NotificationEventEnricher(context, server);
        var userId = Guid.NewGuid();
        var domainEvent = new UserDeletedEvent(userId, "bob", null, "Administrator");

        var data = await enricher.EnrichAsync(domainEvent, new Dictionary<string, object?>());

        data["User.Name"].Should().Be("bob");
        data["User.Role"].Should().Be("Administrator");
        data.Should().NotContainKey("User.Origin");
    }

    [Test]
    public async Task EnrichAsync_ShouldDescribeTheCatalogTitle_WhenARequestIsAvailable()
    {
        using var bed = new DiscoveryTestBed();
        var movieId = bed.AddCatalogMovie("Interstellar", "157336");
        var pictureId = Guid.NewGuid();
        bed.Context.MetadataPictures.Add(new MetadataPicture { Id = pictureId, Type = MetadataPictureType.Poster, MediaId = movieId });
        var request = bed.AddRequest(MediaType.Movie, "157336", MediaRequestStatus.Available);
        request.PosterUrl = "https://image.tmdb.org/t/p/w500/poster.jpg";
        await bed.SaveAsync();

        var data = await EnrichRequestAsync(bed, new MediaRequestAvailableEvent(request, "alice"));

        data["Media.Url"].Should().Be($"https://k7.example/movies/{movieId}");
        data["PictureUrl"].Should().Be($"https://k7.example/api/metadata-pictures/{pictureId}?size=Small");
        data["ImageUrl"].Should().Be(data["PictureUrl"], "the picture of the catalog wins over the poster of the provider");
        data["PosterUrl"].Should().Be("https://image.tmdb.org/t/p/w500/poster.jpg");
    }

    [Test]
    public async Task EnrichAsync_ShouldUseThePosterOfTheProvider_WhenTheCatalogHasNotTheTitle()
    {
        using var bed = new DiscoveryTestBed();
        var request = bed.AddRequest(MediaType.Movie, "157336");
        request.PosterUrl = "https://image.tmdb.org/t/p/w500/poster.jpg";
        await bed.SaveAsync();

        var data = await EnrichRequestAsync(bed, new MediaRequestPendingEvent(request, "alice"));

        data.Should().NotContainKey("Media.Url");
        data["ImageUrl"].Should().Be("https://image.tmdb.org/t/p/w500/poster.jpg");
    }

    [Test]
    public async Task EnrichAsync_ShouldLeaveTheImageEmpty_WhenARequestHasNoPicture()
    {
        using var bed = new DiscoveryTestBed();
        var request = bed.AddRequest(MediaType.Serie, "1399");
        await bed.SaveAsync();

        var data = await EnrichRequestAsync(bed, new MediaRequestPendingEvent(request, "alice"));

        data.Should().ContainKey("ImageUrl");
        data["ImageUrl"].Should().BeNull("a template must render nothing rather than the placeholder");
    }

    [Test]
    public async Task EnrichAsync_ShouldNotTakeAMovie_ForASeriesWithTheSameNumber()
    {
        using var bed = new DiscoveryTestBed();
        bed.AddCatalogMovie("A movie", "1399");
        var request = bed.AddRequest(MediaType.Serie, "1399");
        await bed.SaveAsync();

        var data = await EnrichRequestAsync(bed, new MediaRequestPendingEvent(request, "alice"));

        data.Should().NotContainKey("Media.Url");
    }

    private static Task<IReadOnlyDictionary<string, object?>> EnrichRequestAsync(DiscoveryTestBed bed, MediaRequestEvent domainEvent)
    {
        var server = Substitute.For<INotificationServerInfo>();
        server.Name.Returns("K7");
        server.Url.Returns("https://k7.example/");
        server.Version.Returns("1.0.0");
        var enricher = new NotificationEventEnricher(bed.Context, server);

        return enricher.EnrichAsync(domainEvent, new NotificationEventDataSerializer().Serialize(domainEvent));
    }
}
