using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components.Discovery;
using K7.Clients.Shared.UI.Pages.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Discovery;

/// <summary>
/// A series asked for season by season: the seasons of its page, the request dialog, and the
/// line that says who follows it.
/// </summary>
[TestFixture]
public class SerieRequestTests
{
    private const string ShowId = "1399";

    private IDiscoveryService _service = null!;
    private IK7Snackbar _snackbar = null!;
    private IK7DialogInstance _dialog = null!;

    [SetUp]
    public void SetUp()
    {
        _service = DiscoveryTestSetup.CreateService();
        _snackbar = Substitute.For<IK7Snackbar>();
        _dialog = Substitute.For<IK7DialogInstance>();
    }

    private BunitContext CreateContext() => DiscoveryTestSetup.CreateContext(_service, _snackbar);

    private static ExternalSeasonDto Season(int number, ExternalSeasonState state, int episodes = 10) =>
        new() { Number = number, Name = $"Season {number}", EpisodeCount = episodes, State = state, Year = 2018 + number };

    private static IReadOnlyList<ExternalSeasonDto> Seasons() =>
    [
        Season(1, ExternalSeasonState.Present),
        Season(2, ExternalSeasonState.Partial) with { AvailableEpisodeCount = 4 },
        Season(3, ExternalSeasonState.Requested),
        Season(4, ExternalSeasonState.Absent),
        Season(5, ExternalSeasonState.Absent)
    ];

    private static SerieFollowDto Follow(SerieFollowKind kind, bool active = true, bool canStop = true) =>
        new()
        {
            Id = Guid.NewGuid(),
            Kind = kind,
            ExternalId = ShowId,
            Title = "Glass Orchard",
            UserId = Guid.NewGuid(),
            UserName = "Alex",
            IsActive = active,
            CanStop = canStop
        };

    private static ExternalTitleDetailsDto Show(IReadOnlyList<SerieFollowDto>? follows = null, int? quota = null) =>
        new()
        {
            MediaType = MediaType.Serie,
            ExternalId = ShowId,
            Title = "Glass Orchard",
            CanRequest = true,
            RequestRights = MediaRequestRights.Series,
            QuotaRemaining = quota,
            Seasons = Seasons(),
            SerieFollows = follows ?? []
        };

    private IRenderedComponent<ExternalTitlePage> RenderPage(BunitContext ctx) =>
        ctx.Render<ExternalTitlePage>(parameters => parameters
            .Add(page => page.Kind, "series")
            .Add(page => page.ExternalId, ShowId));

    private static IK7DialogService Choose(BunitContext ctx, MediaRequestChoice? choice)
    {
        var dialogs = ctx.Services.GetRequiredService<IK7DialogService>();
        var reference = Substitute.For<IK7DialogReference>();
        reference.Result.Returns(choice is null ? K7DialogResult.Cancel() : K7DialogResult.Ok(choice));
        dialogs.ShowAsync<MediaRequestDialog>(Arg.Any<string>(), Arg.Any<K7DialogParameters>(), Arg.Any<K7DialogOptions>())
            .Returns(reference);
        return dialogs;
    }

    private IRenderedComponent<MediaRequestDialog> RenderDialog(
        BunitContext ctx,
        IReadOnlyList<string>? rights = null,
        int? quota = null,
        IReadOnlyList<int>? initial = null,
        IReadOnlyList<SerieFollowDto>? follows = null,
        MediaType mediaType = MediaType.Serie,
        IReadOnlyList<ExternalSeasonDto>? seasons = null,
        IReadOnlyList<RequestDestinationDto>? destinations = null) =>
        ctx.Render<MediaRequestDialog>(p => p
            .AddCascadingValue(_dialog)
            .Add(d => d.MediaType, mediaType)
            .Add(d => d.Seasons, seasons ?? (mediaType == MediaType.Serie ? Seasons() : []))
            .Add(d => d.Destinations, destinations ?? [])
            .Add(d => d.Follows, follows ?? [])
            .Add(d => d.RequestRights, rights ?? (mediaType == MediaType.Serie ? MediaRequestRights.Series : MediaRequestRights.Music))
            .Add(d => d.QuotaRemaining, quota)
            .Add(d => d.InitialSeasons, initial ?? []));

    private static void TickSeason(IRenderedComponent<MediaRequestDialog> cut, int number) =>
        cut.Find($"[data-testid=request-season-{number}]").ParentElement!.Click();

    private static bool IsTicked(IRenderedComponent<MediaRequestDialog> cut, int number) =>
        cut.Find($"[data-testid=request-season-{number}]").ParentElement!.QuerySelector("input")!.HasAttribute("checked");

    private static bool IsDisabled(IRenderedComponent<MediaRequestDialog> cut, int number) =>
        cut.Find($"[data-testid=request-season-{number}]").ParentElement!.QuerySelector("input")!.HasAttribute("disabled");

    private MediaRequestChoice Sent()
    {
        var call = _dialog.ReceivedCalls().Single(c => c.GetMethodInfo().Name == nameof(IK7DialogInstance.Close));
        return (MediaRequestChoice)((K7DialogResult)call.GetArguments()[0]!).Data!;
    }

    // ---- The page of a series outside the catalog --------------------------------------

    [Test]
    public void SeasonCard_ShouldShowAnOpaqueChip_WhenTheSeasonIsMissing()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<ExternalSeasonCard>(parameters => parameters
            .Add(card => card.Season, Season(4, ExternalSeasonState.Absent)));

        // An outlined chip has no background: over a poster it could not be read.
        var chip = cut.Find(".external-season-card__state");
        chip.TextContent.Should().Contain("StateAbsent");
        chip.ClassList.Should().NotContain("k7-chip--outlined");
    }

    [Test]
    public void SeriePage_ShouldShowEachSeasonWithItsState()
    {
        _service.GetExternalTitleAsync(MediaType.Serie, ShowId, Arg.Any<CancellationToken>()).Returns(Show());
        using var ctx = CreateContext();

        var cut = RenderPage(ctx);

        cut.WaitForAssertion(() => cut.Find("[data-testid=external-title-seasons]"));
        cut.FindAll("[data-testid=external-title-seasons] .external-season-card").Select(c => c.GetAttribute("data-state"))
            .Should().Equal("present", "partial", "requested", "absent", "absent");
        cut.Find("[data-testid=external-season-2]").TextContent.Should().Contain("StatePartial").And.Contain("EpisodesPartial");
    }

    [Test]
    public void SeriePage_ShouldOpenTheDialogWithTheSeasonTicked_WhenAMissingSeasonIsChosen()
    {
        _service.GetExternalTitleAsync(MediaType.Serie, ShowId, Arg.Any<CancellationToken>()).Returns(Show());
        _service.CreateSerieRequestAsync(ShowId, Arg.Any<MediaRequestOptions>(), Arg.Any<CancellationToken>())
            .Returns(new MediaRequestResult(DiscoveryTestSetup.Request(ShowId, "Glass Orchard", MediaRequestStatus.Pending), null));
        using var ctx = CreateContext();
        var options = new MediaRequestOptions { Seasons = [4] };
        var dialogs = Choose(ctx, new MediaRequestChoice(options, false));
        var cut = RenderPage(ctx);
        cut.WaitForAssertion(() => cut.Find("[data-testid=external-season-4]"));

        cut.Find("[data-testid=external-season-1] a").HasAttribute("onclick").Should().BeFalse("a season on the server leads nowhere");
        cut.Find("[data-testid=external-season-4] a").Click();

        cut.WaitForAssertion(() => _snackbar.Received(1).Add("RequestSentPending", K7Severity.Success, Arg.Any<string?>()));
        dialogs.Received(1).ShowAsync<MediaRequestDialog>(
            Arg.Any<string>(),
            Arg.Is<K7DialogParameters>(p => ((IReadOnlyList<int>)p["InitialSeasons"]!).SequenceEqual(new[] { 4 })),
            Arg.Any<K7DialogOptions>());
        _service.Received(1).CreateSerieRequestAsync(ShowId, options, Arg.Any<CancellationToken>());
    }

    [Test]
    public void SeriePage_ShouldOnlyStartTheFollows_WhenNoSeasonIsAsked()
    {
        _service.GetExternalTitleAsync(MediaType.Serie, ShowId, Arg.Any<CancellationToken>()).Returns(Show());
        _service.FollowSerieAsync(ShowId, Arg.Any<SerieFollowRequest>(), Arg.Any<CancellationToken>())
            .Returns(new SerieFollowResult([Follow(SerieFollowKind.Upcoming, active: false)], null));
        using var ctx = CreateContext();
        Choose(ctx, new MediaRequestChoice(new MediaRequestOptions { FollowUpcomingSeasons = true }, true));
        var cut = RenderPage(ctx);
        cut.WaitForAssertion(() => cut.Find("[data-testid=external-title-request]"));

        cut.Find("[data-testid=external-title-request]").Click();

        cut.WaitForAssertion(() => _snackbar.Received(1).Add("FollowStartedPending", K7Severity.Success, Arg.Any<string?>()));
        _service.Received(1).FollowSerieAsync(
            ShowId, Arg.Is<SerieFollowRequest>(f => f.FollowUpcomingSeasons && !f.FollowWhileWatching), Arg.Any<CancellationToken>());
        _service.DidNotReceive().CreateSerieRequestAsync(Arg.Any<string>(), Arg.Any<MediaRequestOptions>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void SeriePage_ShouldSayWhoFollows_AndStopAFollow_FromTheFollowAction()
    {
        var follow = Follow(SerieFollowKind.Watching);
        _service.GetExternalTitleAsync(MediaType.Serie, ShowId, Arg.Any<CancellationToken>()).Returns(Show([follow]));
        using var ctx = CreateContext();
        var cut = RenderPage(ctx);
        cut.WaitForAssertion(() => cut.Find(".serie-follow-watching").TextContent.Should().Contain("By"));

        cut.Find("[data-testid=serie-follow-state]").TextContent.Should().Contain("Followed");
        cut.Find("[data-testid=external-title-request]");
        cut.Find(".serie-follow-stop-watching").Click();

        cut.WaitForAssertion(() => _snackbar.Received(1).Add("FollowStopped", K7Severity.Success, Arg.Any<string?>()));
        _service.Received(1).StopSerieFollowAsync(follow.Id, Arg.Any<CancellationToken>());
    }

    [Test]
    public void SeriePage_ShouldSayTheQuotaInSeasons()
    {
        _service.GetExternalTitleAsync(MediaType.Serie, ShowId, Arg.Any<CancellationToken>()).Returns(Show(quota: 3));
        using var ctx = CreateContext();

        var cut = RenderPage(ctx);

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("QuotaRemainingSeasons"));
    }

    // ---- The dialog for a series -------------------------------------------------------

    [Test]
    public void Dialog_ShouldShowEverySeason_AndLetOnlyTheMissingOnesBeTicked()
    {
        using var ctx = CreateContext();

        var cut = RenderDialog(ctx, initial: [4]);

        IsTicked(cut, 4).Should().BeTrue("the tile that opened the dialog is ticked");
        IsDisabled(cut, 1).Should().BeTrue();
        IsDisabled(cut, 2).Should().BeTrue("a season the server has in part is on the server");
        IsDisabled(cut, 3).Should().BeTrue();
        cut.Find("[data-testid=request-season-3]").TextContent.Should().Contain("StateRequested");
        IsDisabled(cut, 5).Should().BeFalse();
    }

    [Test]
    public void Dialog_ShouldSendTheTickedSeasonsAndTheFollows()
    {
        using var ctx = CreateContext();
        var cut = RenderDialog(ctx);
        cut.Find("[data-testid=request-dialog-send]").HasAttribute("disabled").Should().BeTrue("nothing is asked yet");

        TickSeason(cut, 5);
        TickSeason(cut, 4);
        cut.Find("[data-testid=request-follow-watching] input").Change(true);
        cut.Find("[data-testid=request-dialog-send]").Click();

        var choice = Sent();
        choice.FollowOnly.Should().BeFalse();
        choice.Options.Seasons.Should().Equal(4, 5);
        choice.Options.WholeSeries.Should().BeFalse();
        choice.Options.FollowWhileWatching.Should().BeTrue();
        choice.Options.FollowUpcomingSeasons.Should().BeFalse();
    }

    [Test]
    public void Dialog_ShouldSendTheWholeSeries()
    {
        using var ctx = CreateContext();
        var cut = RenderDialog(ctx);

        cut.Find("[data-testid=request-whole-series] input").Change(true);

        IsTicked(cut, 4).Should().BeTrue();
        IsDisabled(cut, 4).Should().BeTrue();
        cut.Find("[data-testid=request-dialog-send]").Click();
        Sent().Options.Should().Match<MediaRequestOptions>(o => o.WholeSeries && o.Seasons.Count == 0);
    }

    [Test]
    public void Dialog_ShouldKeepTheWholeSeriesOff_AndCapTheTicks_WhenTheQuotaIsShort()
    {
        using var ctx = CreateContext();

        var cut = RenderDialog(ctx, quota: 1);

        cut.Find("[data-testid=request-whole-series] input").HasAttribute("disabled").Should().BeTrue("two seasons are missing and one is left");
        cut.Find("[data-testid=request-whole-over-quota]");
        TickSeason(cut, 4);
        IsDisabled(cut, 5).Should().BeTrue("the quota is used up");
        cut.Find("[data-testid=request-quota]").TextContent.Should().Contain("QuotaSeasons");
    }

    [Test]
    public void Dialog_ShouldOnlyFollow_WhenNoSeasonIsTicked()
    {
        using var ctx = CreateContext();
        var cut = RenderDialog(ctx);

        cut.Find("[data-testid=request-follow-upcoming] input").Change(true);
        cut.Find("[data-testid=request-dialog-send]").Click();

        Sent().Should().Match<MediaRequestChoice>(c => c.FollowOnly && c.Options.FollowUpcomingSeasons);
    }

    [Test]
    public void Dialog_ShouldNameWhoFollows_OnlyWhenTheServerSaysWho()
    {
        using var ctx = CreateContext();
        var other = Follow(SerieFollowKind.Upcoming) with { UserId = Guid.Empty, UserName = null };
        var own = Follow(SerieFollowKind.Watching) with { IsOwn = true };

        var cut = RenderDialog(ctx, follows: [other, own]);

        cut.Markup.Should().Contain("UpcomingTakenByOther").And.Contain("WatchingTakenByYou");
        cut.Markup.Should().NotContain("Alex");
    }

    [Test]
    public void Dialog_ShouldNotOfferAFollowTheSeriesHas()
    {
        using var ctx = CreateContext();

        var cut = RenderDialog(ctx, follows: [Follow(SerieFollowKind.Upcoming)]);

        cut.FindAll("[data-testid=request-follow-upcoming]").Should().BeEmpty();
        cut.Find("[data-testid=request-follow-watching]");
        cut.Markup.Should().Contain("UpcomingTaken");
    }

    [Test]
    public void Dialog_ShouldOfferOnlyTheWholeSeries_WhenItIsTheOnlyRight()
    {
        using var ctx = CreateContext();

        var cut = RenderDialog(ctx, rights: [MediaRequestRights.SerieWhole]);

        cut.Find("[data-testid=request-whole-series] input").HasAttribute("checked").Should().BeTrue();
        IsDisabled(cut, 4).Should().BeTrue("seasons cannot be chosen one by one");
        cut.FindAll("[data-testid=request-follow-upcoming]").Should().BeEmpty();
        cut.Find("[data-testid=request-dialog-send]").Click();
        Sent().Options.WholeSeries.Should().BeTrue();
    }

    // Season 1 on the server, 2 and 3 missing: following as it is watched starts with season 2.
    private static IReadOnlyList<ExternalSeasonDto> FromSeasonTwo() =>
        [Season(1, ExternalSeasonState.Present), Season(2, ExternalSeasonState.Absent), Season(3, ExternalSeasonState.Absent)];

    private static IReadOnlyList<RequestDestinationDto> TwoLibraries() =>
    [
        new() { LibraryId = Guid.NewGuid(), Title = "Series", IsDefault = true },
        new() { LibraryId = Guid.NewGuid(), Title = "Anime" }
    ];

    private static bool IsSwitchDisabled(IRenderedComponent<MediaRequestDialog> cut, string testId) =>
        cut.Find($"[data-testid={testId}] input").HasAttribute("disabled");

    private static bool IsSwitchOn(IRenderedComponent<MediaRequestDialog> cut, string testId) =>
        cut.Find($"[data-testid={testId}] input").HasAttribute("checked");

    [Test]
    public void Dialog_ShouldLockTheFollowAsItIsWatched_WhenTheWholeSeriesIsChosen()
    {
        using var ctx = CreateContext();
        var cut = RenderDialog(ctx);

        cut.Find("[data-testid=request-whole-series] input").Change(true);

        IsSwitchDisabled(cut, "request-follow-watching").Should().BeTrue("the whole series and following as it is watched exclude each other");
        IsSwitchDisabled(cut, "request-follow-upcoming").Should().BeFalse("the upcoming seasons go with the whole series");
    }

    [Test]
    public void Dialog_ShouldLockTheWholeSeriesAndTheUpcomingSeasons_WhenTheFollowAsItIsWatchedIsChosen()
    {
        using var ctx = CreateContext();
        var cut = RenderDialog(ctx);
        cut.Find("[data-testid=request-follow-upcoming] input").Change(true);

        cut.Find("[data-testid=request-follow-watching] input").Change(true);

        IsSwitchDisabled(cut, "request-whole-series").Should().BeTrue();
        IsSwitchOn(cut, "request-follow-upcoming").Should().BeFalse("following as it is watched makes it redundant");
        IsSwitchDisabled(cut, "request-follow-upcoming").Should().BeTrue();
        cut.Find("[data-testid=request-dialog-send]").Click();
        Sent().Options.Should().Match<MediaRequestOptions>(o => o.FollowWhileWatching && !o.FollowUpcomingSeasons && !o.WholeSeries);
    }

    [Test]
    public void Dialog_ShouldSendARequestStartingWithTheFirstMissingSeason_WhenOnlyFollowingAsItIsWatched()
    {
        using var ctx = CreateContext();
        var cut = RenderDialog(ctx, seasons: FromSeasonTwo());

        cut.Find("[data-testid=request-follow-watching] input").Change(true);

        cut.Find("[data-testid=request-watching-start]").TextContent.Should().Contain("FollowWatchingStart");
        cut.Find("[data-testid=request-dialog-send]").Click();
        var choice = Sent();
        choice.FollowOnly.Should().BeFalse("its first season is asked with the follow");
        choice.Options.Seasons.Should().BeEmpty("the server picks the first season it lacks");
        choice.Options.FollowWhileWatching.Should().BeTrue();
    }

    [Test]
    public void Dialog_ShouldOnlyFollow_WhenTheFirstMissingSeasonIsAlreadyAsked()
    {
        using var ctx = CreateContext();
        var cut = RenderDialog(ctx);

        cut.Find("[data-testid=request-follow-watching] input").Change(true);
        cut.Find("[data-testid=request-dialog-send]").Click();

        Sent().Should().Match<MediaRequestChoice>(c => c.FollowOnly && c.Options.FollowWhileWatching);
    }

    [Test]
    public void Dialog_ShouldShowTheFollowAsItIsWatchedOnAndLocked_AndNoSeasons_WhenItIsTheOnlyRight()
    {
        using var ctx = CreateContext();

        // The dialog opens for the library: the follow is what it sends.
        var cut = RenderDialog(ctx, rights: [MediaRequestRights.SerieWatching], seasons: FromSeasonTwo(), destinations: TwoLibraries());

        cut.FindAll("[data-testid=request-seasons]").Should().BeEmpty("the account may neither choose seasons nor take them all");
        cut.FindAll("[data-testid=request-whole-series]").Should().BeEmpty();
        IsSwitchOn(cut, "request-follow-watching").Should().BeTrue();
        IsSwitchDisabled(cut, "request-follow-watching").Should().BeTrue();
        cut.Find("[data-testid=request-library]");
        cut.Find("[data-testid=request-dialog-send]").Click();
        Sent().Options.FollowWhileWatching.Should().BeTrue();
    }

    [Test]
    public void SeriePage_ShouldSendWithoutTheDialog_WhenTheFollowAsItIsWatchedIsTheOnlyWay()
    {
        var title = Show() with { RequestRights = [MediaRequestRights.SerieWatching], Seasons = FromSeasonTwo() };
        _service.GetExternalTitleAsync(MediaType.Serie, ShowId, Arg.Any<CancellationToken>()).Returns(title);
        _service.CreateSerieRequestAsync(ShowId, Arg.Any<MediaRequestOptions>(), Arg.Any<CancellationToken>())
            .Returns(new MediaRequestResult(DiscoveryTestSetup.Request(ShowId, "Glass Orchard", MediaRequestStatus.Pending), null));
        using var ctx = CreateContext();
        var dialogs = Choose(ctx, null);
        var cut = RenderPage(ctx);
        cut.WaitForAssertion(() => cut.Find("[data-testid=external-title-request]"));

        cut.Find("[data-testid=external-title-request]").Click();

        cut.WaitForAssertion(() => _snackbar.Received(1).Add("RequestSentPending", K7Severity.Success, Arg.Any<string?>()));
        _service.Received(1).CreateSerieRequestAsync(
            ShowId, Arg.Is<MediaRequestOptions>(o => o.FollowWhileWatching && o.Seasons.Count == 0), Arg.Any<CancellationToken>());
        dialogs.DidNotReceive().ShowAsync<MediaRequestDialog>(Arg.Any<string>(), Arg.Any<K7DialogParameters>(), Arg.Any<K7DialogOptions>());
    }

    [Test]
    public void DirectChoice_ShouldOpenTheDialog_WhenThereIsSomethingToChoose()
    {
        var everything = SerieRequestPlan.Of(FromSeasonTwo(), [], MediaRequestRights.Series, null);
        var wholeOnly = SerieRequestPlan.Of(FromSeasonTwo(), [], [MediaRequestRights.SerieWhole], null);

        MediaRequestFlow.DirectChoice(everything, FromSeasonTwo(), [], false).Should().BeNull();
        MediaRequestFlow.DirectChoice(wholeOnly, FromSeasonTwo(), TwoLibraries(), false).Should().BeNull("the library is to choose");
        MediaRequestFlow.DirectChoice(wholeOnly, FromSeasonTwo(), TwoLibraries().Take(1).ToList(), true).Should().BeNull("the profile is to choose");
        MediaRequestFlow.DirectChoice(wholeOnly, FromSeasonTwo(), [], false)!.Options.WholeSeries.Should().BeTrue();
    }

    // ---- The dialog for an artist ------------------------------------------------------

    [Test]
    public void Dialog_ShouldAskWhichKindsOfRelease_ForAnArtist()
    {
        using var ctx = CreateContext();
        var cut = RenderDialog(ctx, mediaType: MediaType.MusicArtist);
        cut.Find("[data-testid=artist-option-album] input").HasAttribute("checked").Should().BeTrue("albums are asked for unless said otherwise");
        cut.FindAll("[data-testid=artist-option-upcoming-only]").Should().BeEmpty("it only means something with a follow");

        cut.Find("[data-testid=artist-option-ep] input").Change(true);
        cut.Find("[data-testid=artist-option-follow] input").Change(true);
        cut.Markup.Should().Contain("FollowHint");
        cut.Find("[data-testid=artist-option-upcoming-only] input").Change(true);
        cut.Find("[data-testid=request-dialog-send]").Click();

        var options = Sent().Options;
        options.ReleaseKinds.Should().Equal(MusicReleaseKinds.Album, MusicReleaseKinds.Ep);
        options.FollowNewReleases.Should().BeTrue();
        options.SkipBackCatalog.Should().BeTrue();
    }

    [Test]
    public void Dialog_ShouldOfferNoKindOfRelease_WhenTheAccountMayAskForOneKindOnly()
    {
        using var ctx = CreateContext();
        var cut = RenderDialog(ctx, rights: [MediaRequestRights.MusicDiscography, MediaRequestRights.MusicKindEp], mediaType: MediaType.MusicArtist);

        cut.FindAll("[data-testid^=artist-option-album], [data-testid=artist-option-ep], [data-testid=artist-option-single]")
            .Should().BeEmpty("there is nothing to choose");
        cut.Markup.Should().NotContain("ArtistKinds");
        cut.Find("[data-testid=request-dialog-send]").Click();

        Sent().Options.ReleaseKinds.Should().Equal(MusicReleaseKinds.Ep);
    }

    [Test]
    public void Dialog_ShouldOfferOnlyTheKindsOfReleaseTheAccountMayAskFor()
    {
        using var ctx = CreateContext();
        var cut = RenderDialog(
            ctx,
            rights: [MediaRequestRights.MusicDiscography, MediaRequestRights.MusicKindEp, MediaRequestRights.MusicKindSingle],
            mediaType: MediaType.MusicArtist);

        cut.FindAll("[data-testid=artist-option-album]").Should().BeEmpty();
        cut.Find("[data-testid=artist-option-ep] input").HasAttribute("checked").Should().BeTrue("albums are out: the first kind allowed is picked");
        cut.Find("[data-testid=artist-option-single] input").Change(true);
        cut.Find("[data-testid=request-dialog-send]").Click();

        Sent().Options.ReleaseKinds.Should().Equal(MusicReleaseKinds.Ep, MusicReleaseKinds.Single);
    }

    [Test]
    public void Dialog_ShouldNotSendAnArtistRequestForNothing()
    {
        using var ctx = CreateContext();
        var cut = RenderDialog(ctx, mediaType: MediaType.MusicArtist);

        cut.Find("[data-testid=artist-option-album] input").Change(false);

        cut.Find("[data-testid=request-dialog-send]").HasAttribute("disabled").Should().BeTrue();
    }

    [Test]
    public void Dialog_ShouldOfferNoFollow_WhenTheRightsOfTheAccountLeaveItOut()
    {
        using var ctx = CreateContext();
        var cut = RenderDialog(ctx, rights: [MediaRequestRights.MusicDiscography, MediaRequestRights.MusicAlbum], mediaType: MediaType.MusicArtist);

        cut.FindAll("[data-testid=artist-option-follow]").Should().BeEmpty();
        cut.FindAll("[data-testid=artist-option-follow-only]").Should().BeEmpty();
        cut.Find("[data-testid=request-dialog-send]").Click();
        Sent().Options.FollowNewReleases.Should().BeFalse();
    }

    [Test]
    public void Dialog_ShouldOnlyFollowWhatComesNext_WhenTheAccountHasNoRightToTheDiscography()
    {
        using var ctx = CreateContext();
        var cut = RenderDialog(ctx, rights: [MediaRequestRights.MusicFollow], mediaType: MediaType.MusicArtist);

        cut.FindAll("[data-testid=artist-option-follow]").Should().BeEmpty("the follow is the only choice");
        cut.Find("[data-testid=artist-option-follow-only]").TextContent.Should().Contain("FollowOnlyHint");
        cut.Find("[data-testid=request-dialog-send]").Click();
        Sent().Options.Should().Match<MediaRequestOptions>(o => o.FollowNewReleases && o.SkipBackCatalog);
    }

    // ---- The follow action -------------------------------------------------------------

    [Test]
    public void FollowMenu_ShouldSayWhatWaits_AndOfferStopOnlyToWhoMay()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<SerieFollowMenu>(p => p.Add(
            l => l.Follows,
            [Follow(SerieFollowKind.Upcoming, active: false), Follow(SerieFollowKind.Watching, canStop: false)]));

        cut.Find("[data-testid=serie-follow-state]").TextContent.Should().Contain("Followed");
        cut.Find(".serie-follow-upcoming").TextContent.Should().Contain("Waiting");
        cut.Find(".serie-follow-watching").TextContent.Should().NotContain("Waiting");
        cut.FindAll(".serie-follow-stop-upcoming").Should().HaveCount(1);
        cut.FindAll(".serie-follow-stop-watching").Should().BeEmpty();
    }

    [Test]
    public void FollowMenu_ShouldSayTheFollowWaits_WhenNoFollowIsActive()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<SerieFollowMenu>(p => p
            .Add(l => l.Follows, [Follow(SerieFollowKind.Upcoming, active: false)])
            .Add(l => l.Compact, true));

        cut.Find("[data-testid=serie-follow-state]").GetAttribute("aria-label").Should().Be("FollowWaiting");
    }

    [Test]
    public void FollowMenu_ShouldRenderNothing_WithoutFollows()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<SerieFollowMenu>();

        cut.Markup.Trim().Should().BeEmpty();
    }
}
