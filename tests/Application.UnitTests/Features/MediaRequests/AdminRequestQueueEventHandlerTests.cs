using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.MediaRequests.EventHandlers;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

[TestFixture]
public class AdminRequestQueueEventHandlerTests
{
    private DiscoveryTestBed _bed = null!;
    private IMediaRequestNotifier _notifier = null!;
    private AdminRequestQueueEventHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _notifier = Substitute.For<IMediaRequestNotifier>();
        _handler = new AdminRequestQueueEventHandler(_notifier, NullLogger<AdminRequestQueueEventHandler>.Instance);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task Handle_ShouldTellTheAdministrators_WhenARequestComesInOrIsDecided()
    {
        var request = _bed.AddRequest(MediaType.Movie, "1");

        await _handler.Handle(new MediaRequestPendingEvent(request, "kaya"), CancellationToken.None);
        await _handler.Handle(new MediaRequestApprovedEvent(request, "kaya"), CancellationToken.None);
        await _handler.Handle(new MediaRequestDeclinedEvent(request, "kaya"), CancellationToken.None);

        await _notifier.Received(3).NotifyAdminRequestQueueChangedAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ShouldNotFail_WhenTheAdministratorsCannotBeTold()
    {
        var request = _bed.AddRequest(MediaType.Movie, "1");
        _notifier.NotifyAdminRequestQueueChangedAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("hub down")));

        var act = () => _handler.Handle(new MediaRequestPendingEvent(request, "kaya"), CancellationToken.None);

        await act.Should().NotThrowAsync();
    }
}
