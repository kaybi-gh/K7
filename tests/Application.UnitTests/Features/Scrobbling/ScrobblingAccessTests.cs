using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Scrobbling.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Settings;
using MockQueryable.NSubstitute;

namespace K7.Server.Application.UnitTests.Features.Scrobbling;

[TestFixture]
public class ScrobblingAccessTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    [TestCase("""{"Enabled":false}""", Roles.Administrator, true)]
    [TestCase("", Roles.Guest, true)]
    [TestCase("", Roles.User, false)]
    public async Task EnsureEnabledAsync_ShouldRefuse_WhenScrobblingIsOff(string settings, string role, bool refused)
    {
        var act = () => Access(role, settings).EnsureEnabledAsync(UserId);

        if (refused)
            (await act.Should().ThrowAsync<ForbiddenAccessException>()).Which.Code.Should().Be(ScrobblingAccess.DisabledCode);
        else
            await act.Should().NotThrowAsync();
    }

    private static ScrobblingAccess Access(string role, string settingsJson)
    {
        var context = Substitute.For<IApplicationDbContext>();
        var users = new List<User> { new() { Id = UserId, IdentityUserId = "identity" } }.BuildMockDbSet();
        var overrides = new List<UserCapabilityOverride>().BuildMockDbSet();
        context.Users.Returns(users);
        context.UserCapabilityOverrides.Returns(overrides);

        var identity = Substitute.For<IIdentityService>();
        identity.GetRolesAsync("identity").Returns([role]);

        var settings = Substitute.For<IServerSettingsService>();
        settings.GetAsync(ServerSettingKeys.Scrobbling, Arg.Any<CancellationToken>()).Returns(settingsJson);

        return new ScrobblingAccess(context, identity, settings);
    }
}
