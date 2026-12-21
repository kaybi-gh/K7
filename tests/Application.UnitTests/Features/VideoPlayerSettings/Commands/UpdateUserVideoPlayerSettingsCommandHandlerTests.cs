using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.VideoPlayerSettings.Commands.UpdateUserVideoPlayerSettings;
using K7.Server.Application.Features.VideoPlayerSettings.Queries.GetEffectiveVideoPlayerSettings;
using K7.Server.Application.UnitTests.Common.Settings;
using K7.Server.Domain.Settings;
using K7.Shared.Dtos;
using MediatR;

namespace K7.Server.Application.UnitTests.Features.VideoPlayerSettings.Commands;

[TestFixture]
public class UpdateUserVideoPlayerSettingsCommandHandlerTests
{
    private readonly VideoPlayerSettingsDto _effective = new() { SkipBackSeconds = 20 };
    private InMemorySettings _settings = null!;
    private IUser _currentUser = null!;
    private IUserVideoPlayerSettingsNotifier _notifier = null!;
    private UpdateUserVideoPlayerSettingsCommandHandler _handler = null!;
    private Guid _userId;

    [SetUp]
    public void SetUp()
    {
        _userId = Guid.NewGuid();
        _settings = new InMemorySettings();
        _currentUser = Substitute.For<IUser>();
        _currentUser.Id.Returns(_userId);
        _currentUser.IdentityId.Returns("identity-user");
        _notifier = Substitute.For<IUserVideoPlayerSettingsNotifier>();
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Any<GetEffectiveVideoPlayerSettingsQuery>(), Arg.Any<CancellationToken>()).Returns(_effective);
        _handler = new UpdateUserVideoPlayerSettingsCommandHandler(_settings.Inherited, _currentUser, sender, _notifier);
    }

    [Test]
    public async Task Handle_ShouldPersistAndNotifyHubWithEffectiveSettings_WhenIdentityIsPresent()
    {
        await _handler.Handle(Command(), CancellationToken.None);

        _settings.Own(_userId, UserSettingKeys.VideoPlayerSettings).Should().NotBeNull();
        await _notifier.Received(1).NotifyVideoPlayerSettingsUpdatedAsync(
            "identity-user",
            _effective,
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ShouldPersistWithoutHubNotify_WhenIdentityIsMissing()
    {
        _currentUser.IdentityId.Returns((string?)null);

        await _handler.Handle(Command(), CancellationToken.None);

        _settings.Own(_userId, UserSettingKeys.VideoPlayerSettings).Should().NotBeNull();
        await _notifier.DidNotReceiveWithAnyArgs().NotifyVideoPlayerSettingsUpdatedAsync(
            default!, default!, default);
    }

    private static UpdateUserVideoPlayerSettingsCommand Command() =>
        new() { Settings = new VideoPlayerSettingsDto { SkipBackSeconds = 20 } };
}
