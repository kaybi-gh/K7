using Ardalis.GuardClauses;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Retrospectives.Commands.OpenRetrospectiveLink;
using K7.Server.Application.Features.Retrospectives.Services;
using K7.Server.Domain.Entities.Retrospectives;
using K7.Server.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.UnitTests.Features.Retrospectives;

[TestFixture]
public class RetrospectiveLinkTests
{
    private const string Token = "a-public-link-token";

    private RetrospectiveTestBed _bed = null!;
    private IRetrospectivePolicy _policy = null!;
    private OpenRetrospectiveLinkCommandHandler _handler = null!;
    private RetrospectiveLink _link = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new RetrospectiveTestBed();
        _bed.AddPlay(_bed.AddTrack("Song"), new DateTime(2025, 3, 1, 10, 0, 0));

        _policy = Substitute.For<IRetrospectivePolicy>();
        _policy.ArePublicLinksEnabledAsync(Arg.Any<CancellationToken>()).Returns(true);
        _policy.HasRetrospectiveAsync(_bed.UserId, Arg.Any<CancellationToken>()).Returns(true);

        _link = new RetrospectiveLink
        {
            Id = Guid.NewGuid(),
            UserId = _bed.UserId,
            TokenHash = ShareTokenHelper.Hash(Token),
            PeriodFrom = new DateOnly(2025, 1, 1),
            PeriodTo = new DateOnly(2025, 12, 31),
            TimeZoneId = "UTC"
        };
        _bed.Context.RetrospectiveLinks.Add(_link);
        _bed.Context.SaveChanges();

        _handler = new OpenRetrospectiveLinkCommandHandler(_bed.Context, _policy, _bed.Builder, _bed.Time);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task Handle_ShouldReturnTheRetrospectiveWithoutIds_AndCountTheAccess()
    {
        var dto = await _handler.Handle(new OpenRetrospectiveLinkCommand(Token), CancellationToken.None);

        dto.OwnerDisplayName.Should().Be("owner");
        dto.TotalPlays.Should().Be(1);
        RetrospectiveItems.Enumerate(dto).Should().OnlyContain(i => i.Id == null);

        _bed.Context.ChangeTracker.Clear();
        var stored = await _bed.Context.RetrospectiveLinks.SingleAsync();
        stored.AccessCount.Should().Be(1);
        stored.LastAccessedAt.Should().NotBeNull();
    }

    [Test]
    public async Task Handle_ShouldAnswerNotFound_WhenTheTokenIsWrong()
    {
        var act = () => _handler.Handle(new OpenRetrospectiveLinkCommand("another-token"), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public async Task Handle_ShouldAnswerNotFound_WhenPublicLinksAreTurnedOff()
    {
        _policy.ArePublicLinksEnabledAsync(Arg.Any<CancellationToken>()).Returns(false);

        var act = () => _handler.Handle(new OpenRetrospectiveLinkCommand(Token), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public async Task Handle_ShouldAnswerNotFound_WhenTheLinkIsRevoked()
    {
        _link.RevokedAt = _bed.Time.Now.AddMinutes(-1);
        await _bed.Context.SaveChangesAsync();

        var act = () => _handler.Handle(new OpenRetrospectiveLinkCommand(Token), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public async Task Handle_ShouldAnswerNotFound_WhenTheLinkIsExpired()
    {
        _link.ExpiresAt = _bed.Time.Now.AddMinutes(-1);
        await _bed.Context.SaveChangesAsync();

        var act = () => _handler.Handle(new OpenRetrospectiveLinkCommand(Token), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public async Task Handle_ShouldAnswerNotFound_WhenTheOwnerLostTheirRetrospective()
    {
        _policy.HasRetrospectiveAsync(_bed.UserId, Arg.Any<CancellationToken>()).Returns(false);

        var act = () => _handler.Handle(new OpenRetrospectiveLinkCommand(Token), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public void GetStatus_ShouldPreferRevokedOverExpired()
    {
        var now = _bed.Time.Now;
        _link.ExpiresAt = now.AddDays(-1);
        _link.GetStatus(now).Should().Be(RetrospectiveLinkStatus.Expired);

        _link.RevokedAt = now;
        _link.GetStatus(now).Should().Be(RetrospectiveLinkStatus.Revoked);
    }

    [Test]
    public void Period_ShouldTellACalendarYearFromAnotherRange()
    {
        RetrospectivePeriod.ForYear(2025, TimeZoneInfo.Utc).Year.Should().Be(2025);
        new RetrospectivePeriod(new DateOnly(2025, 3, 1), new DateOnly(2025, 3, 31), TimeZoneInfo.Utc).Year.Should().BeNull();
        new RetrospectivePeriod(new DateOnly(2025, 3, 1), new DateOnly(2025, 2, 1), TimeZoneInfo.Utc).IsValid.Should().BeFalse();
        new RetrospectivePeriod(new DateOnly(2024, 1, 1), new DateOnly(2025, 6, 1), TimeZoneInfo.Utc).IsValid.Should().BeFalse();
        RetrospectivePeriod.ResolveTimeZone("Not/AZone").Should().Be(TimeZoneInfo.Utc);
    }
}
