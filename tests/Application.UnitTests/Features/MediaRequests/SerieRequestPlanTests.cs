using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

/// <summary>What an account can use on a series: the dialog, the pages and the server read the same rule.</summary>
[TestFixture]
public class SerieRequestPlanTests
{
    private static ExternalSeasonDto Season(int number, ExternalSeasonState state) => new() { Number = number, State = state };

    // Season 1 on the server, 2 and 3 missing.
    private static IReadOnlyList<ExternalSeasonDto> Seasons() =>
        [Season(0, ExternalSeasonState.Absent), Season(1, ExternalSeasonState.Present), Season(2, ExternalSeasonState.Absent), Season(3, ExternalSeasonState.Absent)];

    private static SerieFollowDto Follow(SerieFollowKind kind) =>
        new() { Id = Guid.NewGuid(), Kind = kind, ExternalId = "1399", Title = "Glass Orchard", UserId = Guid.NewGuid() };

    [Test]
    public void Of_ShouldOfferEveryWay_WithEveryRight()
    {
        var plan = SerieRequestPlan.Of(Seasons(), [], MediaRequestRights.Series, null);

        plan.Should().Match<SerieRequestPlan>(p => p.MayWhole && p.MaySeasons && p.MayFollowUpcoming && p.MayFollowWatching);
        plan.OptionCount.Should().Be(4);
        plan.StartSeason.Should().Be(2, "the specials are never asked and season 1 is on the server");
    }

    [Test]
    public void Of_ShouldOfferOnlyTheFollowAsItIsWatched_WhenItIsTheOnlyRight()
    {
        var plan = SerieRequestPlan.Of(Seasons(), [], [MediaRequestRights.SerieWatching], null);

        plan.OptionCount.Should().Be(1);
        plan.MayFollowWatching.Should().BeTrue();
        plan.FollowsOnly.Should().BeTrue();
        plan.CanRequest.Should().BeTrue();
    }

    [Test]
    public void Of_ShouldLeaveOutTheFollowAsItIsWatched_WhenItsFirstSeasonIsOverQuota()
    {
        SerieRequestPlan.Of(Seasons(), [], [MediaRequestRights.SerieWatching], 0).CanRequest.Should().BeFalse();
    }

    [Test]
    public void Of_ShouldKeepTheFollowAsItIsWatched_WhenItAsksNothingAtOnce()
    {
        // The server has every season: the follow asks nothing now, so the quota does not matter.
        IReadOnlyList<ExternalSeasonDto> seasons = [Season(1, ExternalSeasonState.Present), Season(2, ExternalSeasonState.Partial)];

        var plan = SerieRequestPlan.Of(seasons, [], [MediaRequestRights.SerieWatching], 0);

        plan.MayFollowWatching.Should().BeTrue();
        plan.StartSeason.Should().BeNull();
    }

    [Test]
    public void Of_ShouldNotOfferAFollowTheSeriesHas()
    {
        var plan = SerieRequestPlan.Of(Seasons(), [Follow(SerieFollowKind.Watching)], [MediaRequestRights.SerieWatching], null);

        plan.CanRequest.Should().BeFalse();
    }

    [Test]
    public void Of_ShouldNotOfferTheWholeSeries_WhenTheQuotaIsShort()
    {
        var plan = SerieRequestPlan.Of(Seasons(), [], [MediaRequestRights.SerieWhole, MediaRequestRights.SerieSeason], 1);

        plan.MayWhole.Should().BeFalse("two seasons are missing and one is left");
        plan.MaySeasons.Should().BeTrue();
    }

    [Test]
    public void StartSeason_ShouldBeNull_WhenTheFirstMissingSeasonIsAlreadyAsked()
    {
        IReadOnlyList<ExternalSeasonDto> seasons =
            [Season(1, ExternalSeasonState.Present), Season(2, ExternalSeasonState.Requested), Season(3, ExternalSeasonState.Absent)];

        SerieRequestPlan.StartSeasonOf(seasons).Should().BeNull("season 2 is coming: the follow carries on from it");
    }
}
