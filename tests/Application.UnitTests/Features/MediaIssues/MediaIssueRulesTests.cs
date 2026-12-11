using K7.Server.Application.Features.MediaIssues.Commands.CancelMediaIssue;
using K7.Server.Application.Features.MediaIssues.Commands.CreateMediaIssue;
using K7.Server.Application.Features.MediaIssues.Commands.DismissMediaIssue;
using K7.Server.Application.Features.MediaIssues.Commands.ResolveMediaIssue;
using K7.Server.Application.Features.Notifications.EventHandlers;
using K7.Server.Application.Features.Notifications.Services;
using K7.Server.Domain.Common;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;
using K7.Shared.Dtos.Discovery;
using Microsoft.Extensions.DependencyInjection;
using Categories = K7.Shared.Dtos.Discovery.MediaIssueCatalog.Categories;
using Problems = K7.Shared.Dtos.Discovery.MediaIssueCatalog.Problems;

namespace K7.Server.Application.UnitTests.Features.MediaIssues;

/// <summary>The catalog of problems, the validators and what the notification rules receive.</summary>
[TestFixture]
public class MediaIssueRulesTests
{
    private static readonly CreateMediaIssueCommandValidator _create = new();

    private static CreateMediaIssueCommand Command(
        string category = Categories.Video, string problem = Problems.Stutter, string? comment = null, int? trackIndex = null) =>
        new(Guid.NewGuid(), category, problem, trackIndex, null, comment);

    private static MediaIssue Issue(MediaIssueStatus status) => new()
    {
        Id = Guid.NewGuid(),
        UserId = Guid.NewGuid(),
        MediaId = Guid.NewGuid(),
        MediaType = MediaType.SerieEpisode,
        Title = "Good News About Hell",
        Subtitle = "Severance - S01E01",
        Category = Categories.Audio,
        Problem = Problems.AudioOutOfSync,
        TrackLabel = "English - AC3 5.1",
        Comment = "Two seconds late",
        Status = status,
        ResolutionNote = status == MediaIssueStatus.Open ? null : "File replaced"
    };

    private static ServiceCollection ApplicationServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplicationServices();
        return services;
    }

    [TestCase(MediaType.Movie, new[] { Categories.Video, Categories.Audio, Categories.Subtitles, Categories.Metadata, Categories.Other })]
    [TestCase(MediaType.SerieEpisode, new[] { Categories.Video, Categories.Audio, Categories.Subtitles, Categories.Metadata, Categories.Other })]
    [TestCase(MediaType.Serie, new[] { Categories.Metadata, Categories.Other })]
    [TestCase(MediaType.SerieSeason, new[] { Categories.Metadata, Categories.Other })]
    [TestCase(MediaType.MusicArtist, new[] { Categories.Metadata, Categories.Other })]
    [TestCase(MediaType.MusicAlbum, new[] { Categories.Audio, Categories.Metadata, Categories.Other })]
    [TestCase(MediaType.MusicTrack, new[] { Categories.Audio, Categories.Metadata, Categories.Other })]
    public void Catalog_ShouldOfferTheCategoriesThatFitEachKindOfMedia(MediaType mediaType, string[] expected)
    {
        MediaIssueCatalog.CategoriesFor(mediaType).Should().Equal(expected);
    }

    [Test]
    public void Catalog_ShouldKeepTheWrongEpisodeForTheSeries_AndTheWrongTrackForTheMusic()
    {
        MediaIssueCatalog.IsAllowed(MediaType.SerieEpisode, Categories.Metadata, Problems.WrongEpisode).Should().BeTrue();
        MediaIssueCatalog.IsAllowed(MediaType.Movie, Categories.Metadata, Problems.WrongEpisode).Should().BeFalse();
        MediaIssueCatalog.IsAllowed(MediaType.MusicTrack, Categories.Audio, Problems.WrongTrack).Should().BeTrue();
        MediaIssueCatalog.IsAllowed(MediaType.MusicAlbum, Categories.Audio, Problems.WrongTrack).Should().BeFalse();
        MediaIssueCatalog.IsAllowed(MediaType.Movie, Categories.Audio, Problems.Stutter).Should().BeFalse("the problem belongs to another category");
    }

    [TestCase(MediaType.Movie, Categories.Audio, true)]
    [TestCase(MediaType.SerieEpisode, Categories.Subtitles, true)]
    [TestCase(MediaType.Movie, Categories.Video, false)]
    [TestCase(MediaType.MusicTrack, Categories.Audio, false)]
    [TestCase(MediaType.MusicAlbum, Categories.Audio, false)]
    public void Catalog_ShouldPickATrack_OnlyForTheSoundOrTheSubtitlesOfAVideo(MediaType mediaType, string category, bool expected)
    {
        MediaIssueCatalog.PicksTrack(mediaType, category).Should().Be(expected);
    }

    [Test]
    public void CreateValidator_ShouldTakeAKnownProblem()
    {
        _create.Validate(Command()).IsValid.Should().BeTrue();
    }

    [Test]
    public void CreateValidator_ShouldRefuseAnUnknownCategoryOrAProblemOfAnotherCategory()
    {
        _create.Validate(Command(category: "smell")).IsValid.Should().BeFalse();
        _create.Validate(Command(category: Categories.Audio, problem: Problems.Stutter)).IsValid.Should().BeFalse();
    }

    [Test]
    public void CreateValidator_ShouldRequireAComment_ForSomethingElse()
    {
        _create.Validate(Command(Categories.Other, Problems.SomethingElse, comment: "  ")).IsValid.Should().BeFalse();
        _create.Validate(Command(Categories.Other, Problems.SomethingElse, comment: "Cover upside down")).IsValid.Should().BeTrue();
    }

    [Test]
    public void CreateValidator_ShouldBoundTheCommentAndTheTrack()
    {
        _create.Validate(Command(comment: new string('a', MediaIssueCatalog.MaxCommentLength + 1))).IsValid.Should().BeFalse();
        _create.Validate(Command(Categories.Audio, Problems.NoSound, trackIndex: -1)).IsValid.Should().BeFalse();
        _create.Validate(new CreateMediaIssueCommand(Guid.Empty, Categories.Video, Problems.Stutter)).IsValid.Should().BeFalse();
    }

    [Test]
    public void CloseValidators_ShouldBoundTheNote_AndNeedAnId()
    {
        var note = new string('a', MediaIssueCatalog.MaxNoteLength + 1);

        new ResolveMediaIssueCommandValidator().Validate(new ResolveMediaIssueCommand(Guid.NewGuid(), note)).IsValid.Should().BeFalse();
        new DismissMediaIssueCommandValidator().Validate(new DismissMediaIssueCommand(Guid.NewGuid(), note)).IsValid.Should().BeFalse();
        new ResolveMediaIssueCommandValidator().Validate(new ResolveMediaIssueCommand(Guid.NewGuid(), "Fixed")).IsValid.Should().BeTrue();
        new CancelMediaIssueCommandValidator().Validate(new CancelMediaIssueCommand(Guid.Empty)).IsValid.Should().BeFalse();
    }

    [Test]
    public void Events_ShouldCarryTheReport()
    {
        var issue = Issue(MediaIssueStatus.Resolved);

        var closed = new MediaIssueClosedEvent(issue, "viewer");

        closed.IssueId.Should().Be(issue.Id);
        closed.MediaId.Should().Be(issue.MediaId);
        closed.MediaTitle.Should().Be("Good News About Hell");
        closed.MediaSubtitle.Should().Be("Severance - S01E01");
        closed.MediaType.Should().Be(MediaType.SerieEpisode);
        closed.TrackLabel.Should().Be("English - AC3 5.1");
        closed.Comment.Should().Be("Two seconds late");
        closed.UserName.Should().Be("viewer");
        closed.Status.Should().Be(MediaIssueStatus.Resolved);
        closed.ResolutionNote.Should().Be("File replaced");
    }

    [Test]
    public void Serialize_ShouldExposeEveryParameterTheDescriptorsList()
    {
        var serializer = new NotificationEventDataSerializer();
        var descriptors = ApplicationServices()
            .Where(d => d.ServiceType == typeof(INotificationEventDescriptor))
            .Select(d => (INotificationEventDescriptor)Activator.CreateInstance(d.ImplementationType!)!)
            .ToDictionary(d => d.EventTypeName);

        BaseEvent[] events =
        [
            new MediaIssueOpenedEvent(Issue(MediaIssueStatus.Open), "viewer"),
            new MediaIssueClosedEvent(Issue(MediaIssueStatus.Dismissed), "viewer")
        ];

        foreach (var domainEvent in events)
        {
            var data = serializer.Serialize(domainEvent);
            var descriptor = descriptors[domainEvent.GetType().Name];

            descriptor.Category.Should().Be(NotificationEventCategory.Request);
            descriptor.DisplayNameKey.Should().Be("Event" + domainEvent.GetType().Name);
            descriptor.Parameters.Should().OnlyContain(p => data.ContainsKey(p.Name) && !string.IsNullOrWhiteSpace(p.SampleValue));
        }
    }

    [Test]
    public void AddApplicationServices_ShouldSendEveryEventToTheNotificationRules()
    {
        var services = ApplicationServices();

        foreach (var eventType in new[] { typeof(MediaIssueOpenedEvent), typeof(MediaIssueClosedEvent) })
        {
            // Other handlers may listen too (the queue of the administrators): one of them is the rules.
            services.Where(d => d.ServiceType == typeof(MediatR.INotificationHandler<>).MakeGenericType(eventType)
                    && d.ImplementationType == typeof(OutboundNotificationEventHandler<>).MakeGenericType(eventType))
                .Should().ContainSingle(eventType.Name);
        }
    }
}
