using K7.Server.Application.Common.Behaviours;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.MediaRequests.Commands.DeleteMediaRequest;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute.ExceptionExtensions;

namespace K7.Server.Application.UnitTests.Common.Behaviours;

[TestFixture]
public class AdminRequestQueueBehaviourTests
{
    private IMediaRequestNotifier _notifier = null!;

    [SetUp]
    public void SetUp() => _notifier = Substitute.For<IMediaRequestNotifier>();

    private AdminRequestQueueBehaviour<TRequest, Unit> Create<TRequest>() where TRequest : notnull =>
        new(_notifier, NullLogger<AdminRequestQueueBehaviour<TRequest, Unit>>.Instance);

    [Test]
    public async Task Handle_ShouldTellAdministrators_AfterAMarkedCommandSucceeded()
    {
        var handled = false;

        await Create<DeleteMediaRequestCommand>().Handle(
            new DeleteMediaRequestCommand(Guid.NewGuid()),
            async () =>
            {
                await _notifier.DidNotReceive().NotifyAdminRequestQueueChangedAsync(Arg.Any<CancellationToken>());
                handled = true;
                return Unit.Value;
            },
            CancellationToken.None);

        handled.Should().BeTrue();
        await _notifier.Received(1).NotifyAdminRequestQueueChangedAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ShouldSayNothing_ForACommandThatIsNotMarked()
    {
        await Create<Unmarked>().Handle(new Unmarked(), () => Task.FromResult(Unit.Value), CancellationToken.None);

        await _notifier.DidNotReceive().NotifyAdminRequestQueueChangedAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ShouldSayNothing_WhenTheCommandFails()
    {
        var act = () => Create<DeleteMediaRequestCommand>().Handle(
            new DeleteMediaRequestCommand(Guid.NewGuid()),
            () => throw new InvalidOperationException("refused"),
            CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
        await _notifier.DidNotReceive().NotifyAdminRequestQueueChangedAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ShouldNotFailTheCommand_WhenAdministratorsCannotBeTold()
    {
        _notifier.NotifyAdminRequestQueueChangedAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("hub down"));

        var act = () => Create<DeleteMediaRequestCommand>().Handle(
            new DeleteMediaRequestCommand(Guid.NewGuid()), () => Task.FromResult(Unit.Value), CancellationToken.None);

        await act.Should().NotThrowAsync();
    }

    private sealed record Unmarked : IRequest;
}
