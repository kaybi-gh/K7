using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Collections.Services;
using K7.Server.Application.Features.MediaRequests.EventHandlers;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.Features.Notifications.EventHandlers;
using K7.Server.Application.Features.Notifications.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Common;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;
using K7.Server.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

[TestFixture]
public class MediaRequestEventPublisherTests
{
    private DiscoveryTestBed _bed = null!;
    private IDomainEventPublisher _published = null!;
    private MediaRequestEventPublisher _events = null!;
    private WishArrivalService _arrivals = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _published = Substitute.For<IDomainEventPublisher>();

        _events = new MediaRequestEventPublisher(
            _bed.Names, _published, NullLogger<MediaRequestEventPublisher>.Instance);
        _arrivals = new WishArrivalService(_bed.Context, _published, _bed.Time, NullLogger<WishArrivalService>.Instance);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private MediaRequestAvailabilityEventHandler Handler() =>
        new(_bed.Availability, _events, _arrivals, NullLogger<MediaRequestAvailabilityEventHandler>.Instance);

    private static LibraryScanCompletedEvent ScanCompleted() => new(
        new Library
        {
            Title = "Movies",
            MediaType = LibraryMediaType.Movie,
            LibraryGroupId = Guid.NewGuid(),
            MetadataProviderName = "tmdb",
            MetadataLanguage = "fr",
            MetadataFallbackLanguage = "en"
        },
        1,
        0,
        0);

    private static ServiceCollection ApplicationServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplicationServices();
        return services;
    }

    [TestCase(MediaRequestStatus.Pending, typeof(MediaRequestPendingEvent))]
    [TestCase(MediaRequestStatus.Approved, typeof(MediaRequestApprovedEvent))]
    [TestCase(MediaRequestStatus.Declined, typeof(MediaRequestDeclinedEvent))]
    [TestCase(MediaRequestStatus.Failed, typeof(MediaRequestFailedEvent))]
    [TestCase(MediaRequestStatus.Available, typeof(MediaRequestAvailableEvent))]
    public void Create_ShouldGiveTheEventOfTheStatus(MediaRequestStatus status, Type expected)
    {
        var request = _bed.AddRequest(MediaType.Movie, "10", status);

        var created = MediaRequestEventPublisher.Create(request, "viewer");

        created.Should().BeOfType(expected);
        created.RequestId.Should().Be(request.Id);
        created.MediaTitle.Should().Be("Title 10");
        created.UserName.Should().Be("viewer");
    }

    [Test]
    public void Create_ShouldCarryTheReason_OnlyWhenDeclinedOrFailed()
    {
        var request = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Declined);
        request.DeclineReason = "Not for this server";
        request.FailureReason = "HTTP 401";

        MediaRequestEventPublisher.Create(request, null).Reason.Should().Be("Not for this server");
        request.Status = MediaRequestStatus.Failed;
        MediaRequestEventPublisher.Create(request, null).Reason.Should().Be("HTTP 401");
        request.Status = MediaRequestStatus.Approved;
        MediaRequestEventPublisher.Create(request, null).Reason.Should().BeNull();
    }

    [Test]
    public void Serialize_ShouldExposeEveryParameterTheDescriptorsList()
    {
        var request = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Failed);
        request.FailureReason = "HTTP 401";
        request.FulfillerName = "radarr";
        request.ReleaseYear = 2024;
        var item = _bed.AddWish(MediaType.Serie, "20");
        var serializer = new NotificationEventDataSerializer();
        // The link and the pictures of the catalog title come from NotificationEventEnricher.
        var enriched = NotificationParams.RequestImages
            .Where(p => p != NotificationParams.RequestPosterUrl)
            .Select(p => p.Name)
            .ToHashSet();
        var descriptors = ApplicationServices()
            .Where(d => d.ServiceType == typeof(INotificationEventDescriptor))
            .Select(d => (INotificationEventDescriptor)Activator.CreateInstance(d.ImplementationType!)!)
            .ToDictionary(d => d.EventTypeName);

        BaseEvent[] events =
        [
            new MediaRequestPendingEvent(request, "viewer"),
            new MediaRequestApprovedEvent(request, "viewer"),
            new MediaRequestDeclinedEvent(request, "viewer"),
            new MediaRequestFailedEvent(request, "viewer"),
            new MediaRequestAvailableEvent(request, "viewer"),
            new WishTitleAvailableEvent(item, "viewer")
        ];

        foreach (var domainEvent in events)
        {
            var data = serializer.Serialize(domainEvent);
            var descriptor = descriptors[domainEvent.GetType().Name];

            descriptor.Category.Should().Be(NotificationEventCategory.Request);
            descriptor.DisplayNameKey.Should().Be("Event" + domainEvent.GetType().Name);
            descriptor.Parameters.Should().OnlyContain(p =>
                (data.ContainsKey(p.Name) || enriched.Contains(p.Name)) && !string.IsNullOrWhiteSpace(p.SampleValue));
            data.Should().ContainKey(NotificationParams.RequestPosterUrl.Name);
        }
    }

    [Test]
    public void AddApplicationServices_ShouldSendEveryEventToTheNotificationRules()
    {
        var services = ApplicationServices();

        Type[] events =
        [
            typeof(MediaRequestPendingEvent), typeof(MediaRequestApprovedEvent), typeof(MediaRequestDeclinedEvent),
            typeof(MediaRequestFailedEvent), typeof(MediaRequestAvailableEvent), typeof(WishTitleAvailableEvent)
        ];

        foreach (var eventType in events)
        {
            // Other handlers may listen too (the queue of the administrators): one of them is the rules.
            services.Where(d => d.ServiceType == typeof(MediatR.INotificationHandler<>).MakeGenericType(eventType)
                    && d.ImplementationType == typeof(OutboundNotificationEventHandler<>).MakeGenericType(eventType))
                .Should().ContainSingle(eventType.Name);
        }
    }

    [Test]
    public async Task Publish_ShouldNameTheRequester()
    {
        var request = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Approved);
        await _bed.SaveAsync();

        await _events.PublishAsync(request);

        await _published.Received(1).PublishAsync(
            Arg.Is<MediaRequestApprovedEvent>(e => e.UserName == "viewer" && e.ExternalId == "10" && e.ProviderName == "tmdb"),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Publish_ShouldNotThrow_WhenTheRulesCannotBeReached()
    {
        var request = _bed.AddRequest(MediaType.Movie, "10");
        await _bed.SaveAsync();
        _published.PublishAsync(Arg.Any<BaseEvent>(), Arg.Any<CancellationToken>())
            .Returns<Task>(_ => throw new InvalidOperationException("webhook down"));

        var act = () => _events.PublishAsync(request);

        await act.Should().NotThrowAsync();
    }

    [Test]
    public async Task Handle_ShouldAnnounceARequestThatBecameAvailable_Once()
    {
        var request = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Approved);
        _bed.AddRequest(MediaType.Movie, "11", MediaRequestStatus.Approved);
        _bed.AddCatalogMovie("Dune", "10");
        await _bed.SaveAsync();

        await Handler().Handle(ScanCompleted(), CancellationToken.None);
        await Handler().Handle(ScanCompleted(), CancellationToken.None);

        request.Status.Should().Be(MediaRequestStatus.Available);
        await _published.Received(1).PublishAsync(Arg.Any<MediaRequestAvailableEvent>(), Arg.Any<CancellationToken>());
        await _published.Received(1).PublishAsync(
            Arg.Is<MediaRequestAvailableEvent>(e => e.RequestId == request.Id && e.UserName == "viewer"),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ShouldAnnounceAWishedTitle_EvenWhenNoRequestIsOpen()
    {
        _bed.AddWish(MediaType.Movie, "10");
        await _bed.SaveAsync();
        await Handler().Handle(ScanCompleted(), CancellationToken.None);

        _bed.AddCatalogMovie("Dune", "10");
        await _bed.SaveAsync();
        await Handler().Handle(ScanCompleted(), CancellationToken.None);

        await _published.Received(1).PublishAsync(Arg.Any<WishTitleAvailableEvent>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ShouldCheckTheWishesOfARefreshedTitle()
    {
        var item = _bed.AddWish(MediaType.Movie, "10");
        var duneId = _bed.AddCatalogMovie("Dune", "10");
        await _bed.SaveAsync();
        var dune = await _bed.Context.Medias.Include(m => m.ExternalIds).SingleAsync(m => m.Id == duneId);

        await Handler().Handle(new MediaMetadataRefreshedEvent(dune), CancellationToken.None);

        item.MediaId.Should().Be(duneId);
        await _published.Received(1).PublishAsync(Arg.Any<WishTitleAvailableEvent>(), Arg.Any<CancellationToken>());
    }
}
