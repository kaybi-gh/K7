using K7.Server.Domain.Enums;
using K7.Server.Web.Endpoints.Hubs;
using K7.Server.Web.Services;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace K7.Server.Web.SmokeTests;

[TestFixture]
public class MediaRequestNotifierTests
{
    private IHubContext<K7Hub, IK7HubClient> _hubContext = null!;
    private IK7HubClient _group = null!;
    private MediaRequestNotifier _notifier = null!;

    [SetUp]
    public void SetUp()
    {
        _hubContext = Substitute.For<IHubContext<K7Hub, IK7HubClient>>();
        _group = Substitute.For<IK7HubClient>();
        _hubContext.Clients.Group(Arg.Any<string>()).Returns(_group);
        _notifier = new MediaRequestNotifier(_hubContext, NullLogger<MediaRequestNotifier>.Instance);
    }

    [TestCase(MediaRequestStatus.Pending)]
    [TestCase(MediaRequestStatus.Approved)]
    [TestCase(MediaRequestStatus.Declined)]
    [TestCase(MediaRequestStatus.Failed)]
    [TestCase(MediaRequestStatus.Available)]
    public async Task NotifyMediaRequestUpdatedAsync_ShouldTellTheClientsOfTheRequester_WhateverTheStatus(MediaRequestStatus status)
    {
        await _notifier.NotifyMediaRequestUpdatedAsync("identity-1", MediaType.MusicAlbum, "album-1", status);

        _hubContext.Clients.Received(1).Group("identity-1");
        await _group.Received(1).ReceiveMediaRequestUpdated(MediaType.MusicAlbum, "album-1", status);
    }

    [Test]
    public async Task NotifyMediaRequestUpdatedAsync_ShouldTellNobodyElse()
    {
        await _notifier.NotifyMediaRequestUpdatedAsync("identity-1", MediaType.Movie, "10", MediaRequestStatus.Approved);

        // One group, the one of the requester: never every client, never another account.
        _hubContext.Clients.ReceivedCalls().Should().ContainSingle();
        _hubContext.Clients.Received(1).Group("identity-1");
        _group.ReceivedCalls().Should().ContainSingle();
    }

    [Test]
    public async Task NotifyMediaRequestUpdatedAsync_ShouldLetTheFailureOut_WhenTheHubFails()
    {
        // The notifier does not hide a failure: the processor that calls it does, so a request
        // is never failed because its requester could not be told.
        _group.ReceiveMediaRequestUpdated(Arg.Any<MediaType>(), Arg.Any<string>(), Arg.Any<MediaRequestStatus>())
            .Returns<Task>(_ => throw new InvalidOperationException("hub is down"));

        var act = () => _notifier.NotifyMediaRequestUpdatedAsync("identity-1", MediaType.Movie, "10", MediaRequestStatus.Approved);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }
}
