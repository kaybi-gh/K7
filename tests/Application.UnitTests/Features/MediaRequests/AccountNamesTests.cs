using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.MediaIssues.Services;
using K7.Server.Application.Features.MediaRequests.Queries.GetAdminMediaRequests;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

/// <summary>
/// An account without a display name is named by its user name, else its email, everywhere the
/// requests and the problem reports name an account. An account that no longer exists has no name.
/// </summary>
[TestFixture]
public class AccountNamesTests
{
    private DiscoveryTestBed _bed = null!;
    private Guid _named;
    private Guid _mailed;

    [SetUp]
    public async Task SetUp()
    {
        _bed = new DiscoveryTestBed();
        _named = AddNamelessUser("ident-named");
        _mailed = AddNamelessUser("ident-mailed");
        await _bed.SaveAsync();

        _bed.Identity.GetUserNamesAsync(Arg.Any<IEnumerable<string>>())
            .Returns(call => Task.FromResult<IReadOnlyDictionary<string, string?>>(call.Arg<IEnumerable<string>>()
                .ToDictionary(id => id, id => id == "ident-named" ? "kaya" : null)));
        _bed.Identity.GetEmailsAsync(Arg.Any<IEnumerable<string>>())
            .Returns(call => Task.FromResult<IReadOnlyDictionary<string, string?>>(call.Arg<IEnumerable<string>>()
                .ToDictionary(id => id, id => id == "ident-mailed" ? "mailed@example.test" : null)));
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private Guid AddNamelessUser(string identityId)
    {
        var id = Guid.NewGuid();
        _bed.Context.Users.Add(new User { Id = id, IdentityUserId = identityId, DisplayName = null });
        return id;
    }

    private GetAdminMediaRequestsQueryHandler AdminList() =>
        new(_bed.Context, _bed.CurrentUser, _bed.States, _bed.SettingsService, new MediaIssueReader(_bed.Context, _bed.Names), _bed.Names, _bed.AccessFilter);

    [Test]
    public async Task AdminList_ShouldNameTheAuthorTheAccountsWaitingAndTheOneThatAccepted_FromTheIdentityStore()
    {
        var request = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Approved, userId: _named);
        request.AddRequester(_named, request.RequestedAt);
        request.AddRequester(_mailed, request.RequestedAt.AddMinutes(1));
        request.DecidedByUserId = _mailed;
        await _bed.SaveAsync();
        _bed.SetRole(Roles.Administrator);

        var dto = (await AdminList().Handle(new GetAdminMediaRequestsQuery(), CancellationToken.None)).Requests.Single();

        dto.RequestedByName.Should().Be("kaya");
        dto.Requesters.Select(r => r.Name).Should().Equal("kaya", "mailed@example.test");
        dto.DecidedByName.Should().Be("mailed@example.test");
    }

    [Test]
    public async Task AdminList_ShouldNameTheAuthorOfAFollow()
    {
        _bed.Context.SerieFollows.Add(new SerieFollow
        {
            Id = Guid.NewGuid(),
            UserId = _named,
            Kind = SerieFollowKind.Upcoming,
            ProviderName = "tmdb",
            ExternalId = "1399",
            Title = "Glass Orchard"
        });
        await _bed.SaveAsync();
        _bed.SetRole(Roles.Administrator);

        var follows = (await AdminList().Handle(new GetAdminMediaRequestsQuery(), CancellationToken.None)).SerieFollows;

        follows.Should().ContainSingle().Which.UserName.Should().Be("kaya");
    }

    [Test]
    public async Task ProblemReport_ShouldNameItsReporterAndWhoClosedIt()
    {
        var issue = new MediaIssue
        {
            Id = Guid.NewGuid(),
            UserId = _mailed,
            MediaType = MediaType.Movie,
            Title = "Dune",
            Category = "video",
            Problem = "stutter",
            Status = MediaIssueStatus.Resolved,
            ResolvedByUserId = _named
        };

        var dto = await new MediaIssueReader(_bed.Context, _bed.Names).ToDtoAsync(issue);

        dto.ReportedByName.Should().Be("mailed@example.test");
        dto.ResolvedByName.Should().Be("kaya");
    }

    [Test]
    public async Task Notification_ShouldNameTheAuthorOfTheRequest()
    {
        var request = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Approved, userId: _named);
        await _bed.SaveAsync();
        var published = Substitute.For<IDomainEventPublisher>();

        await new MediaRequestEventPublisher(_bed.Names, published, NullLogger<MediaRequestEventPublisher>.Instance).PublishAsync(request);

        await published.Received(1).PublishAsync(
            Arg.Is<MediaRequestApprovedEvent>(e => e.UserName == "kaya"), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Resolver_ShouldAskTheIdentityStoreOnce_ForAWholeList()
    {
        var names = await _bed.Names.ResolveAsync([_named, _mailed, _bed.UserId]);

        names.Should().Contain(_named, "kaya").And.Contain(_mailed, "mailed@example.test").And.Contain(_bed.UserId, "viewer");
        await _bed.Identity.Received(1).GetUserNamesAsync(Arg.Any<IEnumerable<string>>());
        await _bed.Identity.Received(1).GetEmailsAsync(Arg.Any<IEnumerable<string>>());
    }

    [Test]
    public async Task Resolver_ShouldGiveNoName_ToAnAccountThatNoLongerExists()
    {
        var gone = Guid.NewGuid();

        var names = await _bed.Names.ResolveAsync([gone, _named]);

        names.Should().NotContainKey(gone, "the client then says the account is unknown");
        (await _bed.Names.ResolveOneAsync(gone)).Should().BeNull();
    }
}
