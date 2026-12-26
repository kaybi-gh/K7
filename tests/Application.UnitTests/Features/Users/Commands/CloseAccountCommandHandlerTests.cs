using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Users.Commands.DeleteAccount;
using K7.Server.Application.Features.Users.Commands.ToggleUserActive;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Users;
using K7.Server.Infrastructure.Database.Context.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ValidationException = K7.Server.Application.Common.Exceptions.ValidationException;

namespace K7.Server.Application.UnitTests.Features.Users.Commands;

/// <summary>Both ways to close an account: by an administrator, or by its owner.</summary>
[TestFixture]
public class CloseAccountCommandHandlerTests
{
    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private IUserSessionService _sessions = null!;
    private IIdentityService _identityService = null!;
    private User _account = null!;

    [SetUp]
    public async Task SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();
        _context = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options);
        await _context.Database.EnsureCreatedAsync();

        _sessions = Substitute.For<IUserSessionService>();
        _identityService = Substitute.For<IIdentityService>();
        _account = new User { Id = Guid.NewGuid(), IdentityUserId = "account-identity" };
        _context.Users.Add(_account);
        await _context.SaveChangesAsync();
    }

    [TearDown]
    public async Task TearDown()
    {
        await _context.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Test]
    public async Task ToggleUserActive_ShouldRevokeSessions_WhenTheAccountIsTurnedOff()
    {
        await ToggleAsync(isActive: false);

        _account.IsActive.Should().BeFalse();
        await AssertSessionsRevokedAsync(times: 1);
    }

    [Test]
    public async Task ToggleUserActive_ShouldReopenAnAccountClosedByItsOwner_WhenItIsTurnedOn()
    {
        _account.IsActive = false;
        _account.DeletedAt = DateTimeOffset.UtcNow;
        await _context.SaveChangesAsync();

        await ToggleAsync(isActive: true);

        _account.IsActive.Should().BeTrue();
        _account.DeletedAt.Should().BeNull();
        await AssertSessionsRevokedAsync(times: 0);
    }

    [Test]
    public async Task DeleteAccount_ShouldCloseTheAccountAndRevokeSessions_WhenTheCallerIsAUser()
    {
        await DeleteAsync();

        _account.IsActive.Should().BeFalse();
        _account.DeletedAt.Should().NotBeNull();
        await AssertSessionsRevokedAsync(times: 1);
    }

    [Test]
    public async Task DeleteAccount_ShouldBeRefused_WhenTheCallerIsTheGuest()
    {
        _identityService.IsInRoleAsync("account-identity", Roles.Guest).Returns(true);

        await FluentActions.Awaiting(() => DeleteAsync()).Should().ThrowAsync<ForbiddenAccessException>();

        _account.IsActive.Should().BeTrue();
        await AssertSessionsRevokedAsync(times: 0);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("wrong")]
    public async Task DeleteAccount_ShouldBeRefused_WhenThePasswordIsMissingOrWrong(string? password)
    {
        _identityService.HasPasswordAsync("account-identity").Returns(true);
        _identityService.VerifyPasswordAsync("account-identity", "right").Returns(true);

        await FluentActions.Awaiting(() => DeleteAsync(password)).Should().ThrowAsync<ValidationException>();

        _account.IsActive.Should().BeTrue();
        _account.DeletedAt.Should().BeNull();
        await AssertSessionsRevokedAsync(times: 0);
    }

    [Test]
    public async Task DeleteAccount_ShouldCloseTheAccount_WhenThePasswordIsRight()
    {
        _identityService.HasPasswordAsync("account-identity").Returns(true);
        _identityService.VerifyPasswordAsync("account-identity", "right").Returns(true);

        await DeleteAsync("right");

        _account.DeletedAt.Should().NotBeNull();
        await AssertSessionsRevokedAsync(times: 1);
    }

    private Task ToggleAsync(bool isActive) =>
        new ToggleUserActiveCommandHandler(_context, Caller(Guid.NewGuid(), "admin-identity"), _sessions)
            .Handle(new ToggleUserActiveCommand { Id = _account.Id, IsActive = isActive }, CancellationToken.None);

    private Task DeleteAsync(string? password = null) =>
        new DeleteAccountCommandHandler(_context, Caller(_account.Id, "account-identity"), _identityService, _sessions)
            .Handle(new DeleteAccountCommand { CurrentPassword = password }, CancellationToken.None);

    private Task AssertSessionsRevokedAsync(int times) =>
        _sessions.Received(times).RevokeUserSessionsAsync("account-identity", null, false, Arg.Any<CancellationToken>());

    private static IUser Caller(Guid id, string identityId)
    {
        var user = Substitute.For<IUser>();
        user.Id.Returns(id);
        user.IdentityId.Returns(identityId);
        return user;
    }
}
