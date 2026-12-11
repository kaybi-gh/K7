using Ardalis.GuardClauses;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.MediaIssues.Commands.CancelMediaIssue;
using K7.Server.Application.Features.MediaIssues.Commands.CreateMediaIssue;
using K7.Server.Application.Features.MediaIssues.Commands.DeleteMediaIssue;
using K7.Server.Application.Features.MediaIssues.Commands.DismissMediaIssue;
using K7.Server.Application.Features.MediaIssues.Commands.ReopenMediaIssue;
using K7.Server.Application.Features.MediaIssues.Commands.ResolveMediaIssue;
using K7.Server.Application.Features.MediaIssues.Queries.GetAdminMediaIssues;
using K7.Server.Application.Features.MediaIssues.Queries.GetMyMediaIssues;
using K7.Server.Application.Features.MediaIssues.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Common;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;
using K7.Shared.Dtos.Discovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Categories = K7.Shared.Dtos.Discovery.MediaIssueCatalog.Categories;
using Problems = K7.Shared.Dtos.Discovery.MediaIssueCatalog.Problems;
using ValidationException = K7.Server.Application.Common.Exceptions.ValidationException;

namespace K7.Server.Application.UnitTests.Features.MediaIssues;

[TestFixture]
public class MediaIssueHandlersTests
{
    private DiscoveryTestBed _bed = null!;
    private IDomainEventPublisher _published = null!;
    private IMediaRequestNotifier _notifier = null!;
    private MediaIssueReader _reader = null!;
    private MediaIssueEventPublisher _events = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _bed.Settings = new DiscoverySettingsDto { IssuesEnabled = true };
        _published = Substitute.For<IDomainEventPublisher>();
        _notifier = Substitute.For<IMediaRequestNotifier>();
        _reader = new MediaIssueReader(_bed.Context, _bed.Names);
        _events = new MediaIssueEventPublisher(_bed.Context, _published, _notifier, _bed.Names, NullLogger<MediaIssueEventPublisher>.Instance);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private CreateMediaIssueCommandHandler Create() =>
        new(_bed.Context, _bed.CurrentUser, _bed.Access, new MediaAccessFilter(_bed.Context), _reader, _events, _bed.Time);

    private Task<MediaIssueDto> ReportAsync(
        Guid mediaId, string category = Categories.Video, string problem = Problems.Stutter,
        int? trackIndex = null, string? trackLabel = null, string? comment = null, Guid? reportId = null) =>
        Create().Handle(
            new CreateMediaIssueCommand(mediaId, category, problem, trackIndex, trackLabel, comment, reportId),
            CancellationToken.None);

    /// <summary>The catalog lists a child or an artist in the library too, as a scan does.</summary>
    private void Available(params Guid[] mediaIds)
    {
        foreach (var mediaId in mediaIds)
            _bed.Context.MediaLibraryAvailabilities.Add(new MediaLibraryAvailability { MediaId = mediaId, LibraryId = _bed.Catalog.LibraryId });
    }

    private async Task<Guid> AddMovieAsync(string title = "Dune")
    {
        var id = _bed.Catalog.AddMovie(title);
        await _bed.SaveAsync();
        return id;
    }

    private async Task<MediaIssue> AddIssueAsync(MediaIssueStatus status = MediaIssueStatus.Open, Guid? userId = null)
    {
        var mediaId = await AddMovieAsync();
        var issue = new MediaIssue
        {
            Id = Guid.NewGuid(),
            UserId = userId ?? _bed.UserId,
            MediaId = mediaId,
            MediaType = MediaType.Movie,
            Title = "Dune",
            Category = Categories.Video,
            Problem = Problems.Stutter,
            Status = status,
            ReportedAt = _bed.Time.GetUtcNow()
        };
        _bed.Context.MediaIssues.Add(issue);
        await _bed.SaveAsync();
        return issue;
    }

    private Guid AddAdministrator()
    {
        var adminId = _bed.Catalog.AddOtherUser();
        _bed.SignInAs(adminId, Roles.Administrator);
        return adminId;
    }

    [Test]
    public async Task Create_ShouldOpenTheProblem_AndTellTheRules()
    {
        var mediaId = await AddMovieAsync();

        var dto = await ReportAsync(mediaId, comment: "  From minute 12  ");

        dto.Status.Should().Be(MediaIssueStatus.Open);
        dto.Title.Should().Be("Dune");
        dto.MediaType.Should().Be(MediaType.Movie);
        dto.ReportedByName.Should().Be("viewer");
        dto.Comment.Should().Be("From minute 12");
        dto.Created.Should().Be(_bed.Time.GetUtcNow());
        var issue = await _bed.Context.MediaIssues.SingleAsync();
        issue.UserId.Should().Be(_bed.UserId);
        await _published.Received(1).PublishAsync(
            Arg.Is<MediaIssueOpenedEvent>(e => e.IssueId == issue.Id && e.MediaTitle == "Dune" && e.UserName == "viewer" && e.Problem == Problems.Stutter),
            Arg.Any<CancellationToken>());
        await _notifier.DidNotReceive().NotifyMediaIssueUpdatedAsync(
            Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<MediaIssueStatus>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Create_ShouldKeepTheTrack_ForTheSoundOfAMovie()
    {
        var mediaId = await AddMovieAsync();

        var dto = await ReportAsync(mediaId, Categories.Audio, Problems.AudioOutOfSync, trackIndex: 2, trackLabel: " English - AC3 5.1 ");

        dto.TrackIndex.Should().Be(2);
        dto.TrackLabel.Should().Be("English - AC3 5.1");
    }

    [Test]
    public async Task Create_ShouldRefuseATrack_ForTheSoundOfAnAlbum()
    {
        var (albumId, _) = _bed.Catalog.AddAlbum("Discovery");
        await _bed.SaveAsync();

        var act = () => ReportAsync(albumId, Categories.Audio, Problems.NoSound, trackIndex: 1);

        await act.Should().ThrowAsync<ValidationException>();
    }

    [Test]
    public async Task Create_ShouldRefuseAProblemThatDoesNotFitTheMedia()
    {
        var artistId = _bed.Catalog.AddArtist("Daft Punk");
        Available(artistId);
        await _bed.SaveAsync();

        var act = () => ReportAsync(artistId, Categories.Video, Problems.Stutter);

        await act.Should().ThrowAsync<ValidationException>();
        (await _bed.Context.MediaIssues.CountAsync()).Should().Be(0);
    }

    [Test]
    public async Task Create_ShouldDescribeAnEpisodeWithItsSeriesAndNumber()
    {
        var (serieId, episodes) = _bed.Catalog.AddSerie("Severance", episodes: 2);
        Available(episodes[1]);
        await _bed.SaveAsync();

        var dto = await ReportAsync(episodes[1], Categories.Metadata, Problems.WrongEpisode);

        dto.Title.Should().Be("Episode 2");
        dto.Subtitle.Should().Be("Severance - S01E02");
        dto.ParentMediaId.Should().Be(serieId);
        dto.SeasonNumber.Should().Be(1);
        dto.EpisodeNumber.Should().Be(2);
    }

    [Test]
    public async Task Create_ShouldPlaceATrackInItsAlbum()
    {
        var (albumId, tracks) = _bed.Catalog.AddAlbum("Discovery");
        Available(tracks[0]);
        await _bed.SaveAsync();

        var dto = await ReportAsync(tracks[0], Categories.Audio, Problems.DamagedSound);

        dto.ParentMediaId.Should().Be(albumId);
    }

    [Test]
    public async Task Create_ShouldRefuseASecondOpenReportOfTheSameProblem_ButTakeAnotherProblem()
    {
        var mediaId = await AddMovieAsync();
        await ReportAsync(mediaId);

        var again = () => ReportAsync(mediaId);
        var other = () => ReportAsync(mediaId, Categories.Video, Problems.LowQuality);

        (await again.Should().ThrowAsync<UnprocessableEntityException>())
            .Which.Message.Should().Contain(MediaIssueErrorCodes.AlreadyReported);
        await other.Should().NotThrowAsync();
    }

    [Test]
    public async Task Create_ShouldTakeTheSameProblemAgain_OnceTheFirstIsClosed()
    {
        var issue = await AddIssueAsync(MediaIssueStatus.Resolved);

        var act = () => ReportAsync(issue.MediaId!.Value);

        await act.Should().NotThrowAsync();
    }

    [Test]
    public async Task Create_ShouldBeForbidden_WhenProblemReportsAreOff()
    {
        var mediaId = await AddMovieAsync();
        _bed.Settings = new DiscoverySettingsDto { IssuesEnabled = false };

        var act = () => ReportAsync(mediaId);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task Create_ShouldBeForbidden_WhenTheCapabilityIsTakenFromTheAccount()
    {
        var mediaId = await AddMovieAsync();
        _bed.Context.UserCapabilityOverrides.Add(new UserCapabilityOverride
        {
            Id = Guid.NewGuid(),
            UserId = _bed.UserId,
            Capability = Capability.CanReportIssues,
            Enabled = false
        });
        await _bed.SaveAsync();

        var act = () => ReportAsync(mediaId);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task Create_ShouldSayTheMediaIsMissing_WhenTheAccountCannotOpenIt()
    {
        var mediaId = await AddMovieAsync();
        _bed.Context.UserMediaExclusions.Add(new UserMediaExclusion
        {
            Id = Guid.NewGuid(),
            UserId = _bed.UserId,
            MediaId = mediaId,
            IsAdminExcluded = true
        });
        await _bed.SaveAsync();

        var act = () => ReportAsync(mediaId);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public async Task Create_ShouldLinkOnlyAPlaybackReportOfTheAccount()
    {
        var mediaId = await AddMovieAsync();
        var other = _bed.Catalog.AddOtherUser();
        var mine = new ClientDiagnosticArchive { Id = Guid.NewGuid(), UserId = _bed.UserId, CreatedAt = _bed.Time.GetUtcNow() };
        var theirs = new ClientDiagnosticArchive { Id = Guid.NewGuid(), UserId = other, CreatedAt = _bed.Time.GetUtcNow() };
        _bed.Context.ClientDiagnosticArchives.AddRange(mine, theirs);
        await _bed.SaveAsync();

        var linked = await ReportAsync(mediaId, reportId: mine.Id);
        var dropped = await ReportAsync(mediaId, Categories.Video, Problems.LowQuality, reportId: theirs.Id);
        var unknown = await ReportAsync(mediaId, Categories.Video, Problems.DamagedPicture, reportId: Guid.NewGuid());

        linked.ClientReportId.Should().Be(mine.Id);
        dropped.ClientReportId.Should().BeNull();
        unknown.ClientReportId.Should().BeNull();
    }

    [Test]
    public async Task Cancel_ShouldRemoveAnOpenProblemOfTheAccount()
    {
        var issue = await AddIssueAsync();

        await new CancelMediaIssueCommandHandler(_bed.Context, _bed.CurrentUser)
            .Handle(new CancelMediaIssueCommand(issue.Id), CancellationToken.None);

        (await _bed.Context.MediaIssues.CountAsync()).Should().Be(0);
    }

    [Test]
    public async Task Cancel_ShouldSayTheProblemIsMissing_WhenItIsAnotherAccounts()
    {
        var issue = await AddIssueAsync(userId: _bed.Catalog.AddOtherUser());

        var act = () => new CancelMediaIssueCommandHandler(_bed.Context, _bed.CurrentUser)
            .Handle(new CancelMediaIssueCommand(issue.Id), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public async Task Cancel_ShouldBeForbidden_OnceTheProblemIsClosed()
    {
        var issue = await AddIssueAsync(MediaIssueStatus.Resolved);

        var act = () => new CancelMediaIssueCommandHandler(_bed.Context, _bed.CurrentUser)
            .Handle(new CancelMediaIssueCommand(issue.Id), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task Resolve_ShouldCloseTheProblem_TellTheRules_AndTheReporter()
    {
        var issue = await AddIssueAsync();
        var adminId = AddAdministrator();
        await _bed.SaveAsync();

        var dto = await new ResolveMediaIssueCommandHandler(_bed.Context, _bed.CurrentUser, _reader, _events, _bed.Time)
            .Handle(new ResolveMediaIssueCommand(issue.Id, " File replaced "), CancellationToken.None);

        dto.Status.Should().Be(MediaIssueStatus.Resolved);
        dto.ResolutionNote.Should().Be("File replaced");
        dto.ResolvedByName.Should().Be($"user-{adminId}");
        dto.ResolvedAt.Should().Be(_bed.Time.GetUtcNow());
        await _published.Received(1).PublishAsync(
            Arg.Is<MediaIssueClosedEvent>(e => e.IssueId == issue.Id && e.Status == MediaIssueStatus.Resolved && e.ResolutionNote == "File replaced" && e.UserName == "viewer"),
            Arg.Any<CancellationToken>());
        await _notifier.Received(1).NotifyMediaIssueUpdatedAsync("ident", issue.Id, MediaIssueStatus.Resolved, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Dismiss_ShouldCloseTheProblemWithoutANote()
    {
        var issue = await AddIssueAsync();
        AddAdministrator();
        await _bed.SaveAsync();

        var dto = await new DismissMediaIssueCommandHandler(_bed.Context, _bed.CurrentUser, _reader, _events, _bed.Time)
            .Handle(new DismissMediaIssueCommand(issue.Id, "   "), CancellationToken.None);

        dto.Status.Should().Be(MediaIssueStatus.Dismissed);
        dto.ResolutionNote.Should().BeNull();
        await _published.Received(1).PublishAsync(
            Arg.Is<MediaIssueClosedEvent>(e => e.Status == MediaIssueStatus.Dismissed), Arg.Any<CancellationToken>());
        await _notifier.Received(1).NotifyMediaIssueUpdatedAsync("ident", issue.Id, MediaIssueStatus.Dismissed, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Resolve_ShouldBeRefused_WhenTheProblemIsNotOpen()
    {
        var issue = await AddIssueAsync(MediaIssueStatus.Dismissed);
        AddAdministrator();
        await _bed.SaveAsync();

        var act = () => new ResolveMediaIssueCommandHandler(_bed.Context, _bed.CurrentUser, _reader, _events, _bed.Time)
            .Handle(new ResolveMediaIssueCommand(issue.Id), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>())
            .Which.Message.Should().Contain(MediaIssueErrorCodes.NotOpen);
    }

    [Test]
    public async Task Reopen_ShouldOpenAClosedProblemAgain_AndForgetHowItWasClosed()
    {
        var issue = await AddIssueAsync(MediaIssueStatus.Resolved);
        issue.ResolutionNote = "Fixed";
        issue.ResolvedAt = _bed.Time.GetUtcNow();
        await _bed.SaveAsync();

        var dto = await new ReopenMediaIssueCommandHandler(_bed.Context, _reader, _events)
            .Handle(new ReopenMediaIssueCommand(issue.Id), CancellationToken.None);

        dto.Status.Should().Be(MediaIssueStatus.Open);
        dto.ResolutionNote.Should().BeNull();
        dto.ResolvedAt.Should().BeNull();
        await _notifier.Received(1).NotifyMediaIssueUpdatedAsync("ident", issue.Id, MediaIssueStatus.Open, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Reopen_ShouldBeRefused_WhenTheProblemIsOpen()
    {
        var issue = await AddIssueAsync();

        var act = () => new ReopenMediaIssueCommandHandler(_bed.Context, _reader, _events)
            .Handle(new ReopenMediaIssueCommand(issue.Id), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>())
            .Which.Message.Should().Contain(MediaIssueErrorCodes.AlreadyOpen);
    }

    [Test]
    public async Task Reopen_ShouldBeRefused_WhenTheReporterOpenedTheSameProblemAgain()
    {
        var issue = await AddIssueAsync(MediaIssueStatus.Resolved);
        await ReportAsync(issue.MediaId!.Value);

        var act = () => new ReopenMediaIssueCommandHandler(_bed.Context, _reader, _events)
            .Handle(new ReopenMediaIssueCommand(issue.Id), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>())
            .Which.Message.Should().Contain(MediaIssueErrorCodes.AlreadyReported);
    }

    [Test]
    public async Task Delete_ShouldRemoveAClosedProblem()
    {
        var issue = await AddIssueAsync(MediaIssueStatus.Resolved);

        await new DeleteMediaIssueCommandHandler(_bed.Context)
            .Handle(new DeleteMediaIssueCommand(issue.Id), CancellationToken.None);

        (await _bed.Context.MediaIssues.CountAsync()).Should().Be(0);
    }

    [Test]
    public async Task Delete_ShouldSayTheProblemIsMissing_WhenItIsUnknown()
    {
        var act = () => new DeleteMediaIssueCommandHandler(_bed.Context)
            .Handle(new DeleteMediaIssueCommand(Guid.NewGuid()), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public async Task Lists_ShouldGiveTheAccountItsOwnProblems_AndTheAdministratorEveryOne()
    {
        var mine = await AddIssueAsync();
        await AddIssueAsync(userId: _bed.Catalog.AddOtherUser());

        var own = await new GetMyMediaIssuesQueryHandler(_bed.CurrentUser, _reader)
            .Handle(new GetMyMediaIssuesQuery(), CancellationToken.None);
        var all = await new GetAdminMediaIssuesQueryHandler(_reader)
            .Handle(new GetAdminMediaIssuesQuery(), CancellationToken.None);

        own.Select(i => i.Id).Should().Equal(mine.Id);
        all.Should().HaveCount(2);
    }

    [Test]
    public async Task Publish_ShouldNotThrow_WhenTheRulesCannotBeReached()
    {
        var issue = await AddIssueAsync();
        _published.PublishAsync(Arg.Any<BaseEvent>(), Arg.Any<CancellationToken>())
            .Returns<Task>(_ => throw new InvalidOperationException("webhook down"));
        _notifier.NotifyMediaIssueUpdatedAsync(Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<MediaIssueStatus>(), Arg.Any<CancellationToken>())
            .Returns<Task>(_ => throw new InvalidOperationException("hub down"));

        var publish = () => _events.PublishAsync(issue);
        var notify = () => _events.NotifyReporterAsync(issue);

        await publish.Should().NotThrowAsync();
        await notify.Should().NotThrowAsync();
    }

    [Test]
    public async Task Access_ShouldOfferProblemReports_OnlyWhileTheSwitchIsOn()
    {
        (await _bed.Access.GetAsync()).Issues.Should().BeTrue();

        _bed.Settings = new DiscoverySettingsDto { IssuesEnabled = false };

        (await _bed.Access.GetAsync()).Issues.Should().BeFalse();
    }
}
