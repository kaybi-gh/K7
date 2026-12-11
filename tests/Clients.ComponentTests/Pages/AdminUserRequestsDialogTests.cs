using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Pages.Admin.Dialogs;
using K7.Shared.Dtos.Discovery;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Pages;

[TestFixture]
public class AdminUserRequestsDialogTests
{
    private IK7DialogInstance _dialog = null!;

    [SetUp]
    public void SetUp() => _dialog = Substitute.For<IK7DialogInstance>();

    /// <summary>Each key is its own text, followed by its first argument so a formatted value stays visible.</summary>
    internal static void AddLocalizer<T>(BunitContext ctx)
    {
        var localizer = Substitute.For<IStringLocalizer<T>>();
        localizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), $"{call.Arg<string>()} {{0}}"));
        ctx.Services.AddSingleton(localizer);
    }

    internal static AdminUserMediaRequestsDto Data(bool requestsEnabled = true, UserMediaRequestPolicyDto? policy = null) => new()
    {
        RequestsEnabled = requestsEnabled,
        RequestCount = 4,
        Policy = policy ?? new UserMediaRequestPolicyDto(),
        ServerQuotas = new Dictionary<string, MediaRequestQuotaDto>
        {
            [MediaRequestQuotaKinds.Movie] = new() { Limit = 5, Days = 7 },
            [MediaRequestQuotaKinds.Serie] = new() { Limit = 0, Days = 7 },
            [MediaRequestQuotaKinds.Album] = new() { Limit = 10, Days = 30 },
            [MediaRequestQuotaKinds.Artist] = new() { Limit = 1, Days = 7 }
        },
        DefaultRights = new MediaRequestRightsDto { Music = [MediaRequestRights.MusicAlbum] }
    };

    private static BunitContext CreateContext()
    {
        var ctx = new BunitContext();
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        AddLocalizer<AdminUserRequestsDialog>(ctx);
        AddLocalizer<SharedResource>(ctx);
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        return ctx;
    }

    private IRenderedComponent<AdminUserRequestsDialog> Render(BunitContext ctx, AdminUserMediaRequestsDto data) =>
        ctx.Render<AdminUserRequestsDialog>(p => p
            .AddCascadingValue(_dialog)
            .Add(d => d.Data, data));

    private static void Pick(IRenderedComponent<AdminUserRequestsDialog> cut, string testId, string option) =>
        cut.FindAll($"[data-testid='{testId}'] .k7-select-option").Single(o => o.TextContent.Trim() == option).Click();

    /// <summary>Presses Save and gives what the dialog closed with.</summary>
    private UserMediaRequestPolicyDto Save(IRenderedComponent<AdminUserRequestsDialog> cut)
    {
        cut.Find("[data-testid='user-requests-save']").Click();
        var call = _dialog.ReceivedCalls().Single(c => c.GetMethodInfo().Name == nameof(IK7DialogInstance.Close));
        var result = (K7DialogResult)call.GetArguments()[0]!;
        result.Canceled.Should().BeFalse();
        return (UserMediaRequestPolicyDto)result.Data!;
    }

    private const int Series = 1;
    private const int Music = 2;
    private const int Advanced = 3;

    /// <summary>Opens the tab of one kind of media: only its fields are on screen.</summary>
    private static void Tab(IRenderedComponent<AdminUserRequestsDialog> cut, int index) =>
        cut.FindAll("[role=tab]")[index].Click();

    private static string Field(IRenderedComponent<AdminUserRequestsDialog> cut, string testId) =>
        cut.Find($"[data-testid='{testId}']").GetAttribute("value") ?? "";

    [Test]
    public void Render_ShouldOpenOnTheValuesOfTheServer_WhenTheAccountHasNothingOfItsOwn()
    {
        using var ctx = CreateContext();

        var cut = Render(ctx, Data());

        Field(cut, "user-quota-movie-limit").Should().Be("5");
        Field(cut, "user-quota-movie-days").Should().Be("7");
        cut.Markup.Should().Contain("ServerQuota 5");
        cut.Find("[data-testid='user-rights-movies'] input").HasAttribute("checked").Should().BeTrue();
        cut.FindAll("[role=tab]").Select(tab => tab.TextContent.Trim()).Should().Equal("KindMovies {0}", "KindSeries {0}", "KindMusic {0}", "KindAdvanced {0}");
        cut.FindAll(".k7-select").Should().BeEmpty("the movies have a switch, not a choice among several");

        Tab(cut, Series);
        Field(cut, "user-quota-serie-limit").Should().Be("0");
        cut.Markup.Should().Contain("ServerQuotaUnlimited").And.Contain("RightSerieWatchingHint");
        cut.Find("[data-testid='user-quota-serie-days']").HasAttribute("disabled").Should().BeFalse("the period stays open without a limit, as on the settings of the server");

        Tab(cut, Music);
        Field(cut, "user-quota-album-limit").Should().Be("10");
        cut.Find("[data-testid='user-rights-music'] .k7-select-text").TextContent.Should().Contain("RightMusicAlbum");
        cut.Find("[data-testid='user-requests-reset']").HasAttribute("disabled").Should().BeTrue("there is nothing to undo");
    }

    [Test]
    public void Render_ShouldOpenOnTheChoicesOfTheAccount()
    {
        using var ctx = CreateContext();

        var cut = Render(ctx, Data(policy: new UserMediaRequestPolicyDto
        {
            Quotas = new()
            {
                [MediaRequestQuotaKinds.Movie] = new() { Mode = MediaRequestQuotaMode.Unlimited },
                [MediaRequestQuotaKinds.Album] = new() { Mode = MediaRequestQuotaMode.Custom, Limit = 2, Days = 14 }
            },
            MovieRights = [],
            MusicRights = []
        }));

        Field(cut, "user-quota-movie-limit").Should().Be("0");
        cut.Find("[data-testid='user-rights-movies'] input").HasAttribute("checked").Should().BeFalse();
        Tab(cut, Music);
        Field(cut, "user-quota-album-limit").Should().Be("2");
        Field(cut, "user-quota-album-days").Should().Be("14");
        cut.Find("[data-testid='user-rights-music'] .k7-select-text").TextContent.Should().Contain("RightsNone");
        cut.Find("[data-testid='user-requests-reset']").HasAttribute("disabled").Should().BeFalse();
    }

    [Test]
    public void Save_ShouldKeepOnlyTheQuotasThatDifferFromTheServer()
    {
        using var ctx = CreateContext();
        var cut = Render(ctx, Data());

        cut.Find("[data-testid='user-quota-movie-limit']").Change("0");
        Tab(cut, Music);
        cut.Find("[data-testid='user-quota-album-limit']").Change("3");
        cut.Find("[data-testid='user-quota-artist-days']").Change("8");

        var policy = Save(cut);
        policy.Quotas[MediaRequestQuotaKinds.Album].Should().Be(
            new MediaRequestQuotaOverrideDto { Mode = MediaRequestQuotaMode.Custom, Limit = 3, Days = 30 });
        policy.Quotas[MediaRequestQuotaKinds.Movie].Mode.Should().Be(MediaRequestQuotaMode.Unlimited);
        policy.Quotas[MediaRequestQuotaKinds.Artist].Should().Be(
            new MediaRequestQuotaOverrideDto { Mode = MediaRequestQuotaMode.Custom, Limit = 1, Days = 8 },
            "a period alone is a choice of the account too");
        policy.Quotas.Should().NotContainKey(MediaRequestQuotaKinds.Serie);
    }

    [Test]
    public void Save_ShouldKeepThePeriodTyped_WhenTheLimitIsZero_AndShowItWhenReopened()
    {
        using var ctx = CreateContext();
        var cut = Render(ctx, Data());

        cut.Find("[data-testid='user-quota-movie-limit']").Change("0");
        cut.Find("[data-testid='user-quota-movie-days']").Change("8");
        Tab(cut, Series);
        cut.Find("[data-testid='user-quota-serie-days']").Change("8");

        var policy = Save(cut);
        policy.Quotas[MediaRequestQuotaKinds.Movie].Should().Be(
            new MediaRequestQuotaOverrideDto { Mode = MediaRequestQuotaMode.Unlimited, Days = 8 });
        policy.Quotas[MediaRequestQuotaKinds.Serie].Should().Be(
            new MediaRequestQuotaOverrideDto { Mode = MediaRequestQuotaMode.Unlimited, Days = 8 },
            "a period alone differs from a server without a limit too");

        var reopened = Render(ctx, Data(policy: policy));
        Field(reopened, "user-quota-movie-limit").Should().Be("0");
        Field(reopened, "user-quota-movie-days").Should().Be("8");
        Tab(reopened, Series);
        Field(reopened, "user-quota-serie-days").Should().Be("8");
    }

    [Test]
    public void Save_ShouldGiveBackTheRightsPicked()
    {
        using var ctx = CreateContext();
        var cut = Render(ctx, Data());

        cut.Find("[data-testid='user-rights-movies'] input").Change(false);
        Tab(cut, Series);
        Pick(cut, "user-rights-series", "RightSerieWatching {0}");
        Tab(cut, Music);
        Pick(cut, "user-rights-music", "RightMusicFollow {0}");

        var policy = Save(cut);
        policy.MusicRights.Should().Equal([MediaRequestRights.MusicAlbum, MediaRequestRights.MusicFollow, .. MediaRequestRights.MusicReleaseKindRights],
            "a server that names no kind of release allows them all");
        policy.SerieRights.Should().Equal(MediaRequestRights.SerieWhole, MediaRequestRights.SerieSeason, MediaRequestRights.SerieUpcoming);
        policy.MovieRights.Should().BeEmpty();
    }

    [Test]
    public void Save_ShouldFollowTheServerAgain_WhenTheValuesOfTheServerArePutBack()
    {
        using var ctx = CreateContext();
        var cut = Render(ctx, Data(policy: new UserMediaRequestPolicyDto
        {
            Quotas = new() { [MediaRequestQuotaKinds.Movie] = new() { Mode = MediaRequestQuotaMode.Custom, Limit = 2, Days = 7 } },
            MusicRights = [],
            MovieRights = []
        }));

        cut.Find("[data-testid='user-quota-movie-limit']").Change("5");
        cut.Find("[data-testid='user-rights-movies'] input").Change(true);
        Tab(cut, Music);
        Pick(cut, "user-rights-music", "RightMusicAlbum {0}");

        Save(cut).IsDefault.Should().BeTrue();
    }

    [Test]
    public void ResetToServer_ShouldPutEveryFieldBackOnTheServer_ToBeSaved()
    {
        using var ctx = CreateContext();
        var cut = Render(ctx, Data(policy: new UserMediaRequestPolicyDto
        {
            Quotas = new() { [MediaRequestQuotaKinds.Movie] = new() { Mode = MediaRequestQuotaMode.Unlimited } },
            MovieRights = [],
            MusicRights = [MediaRequestRights.MusicFollow],
            SerieRights = []
        }));

        cut.Find("[data-testid='user-requests-reset']").Click();

        Field(cut, "user-quota-movie-limit").Should().Be("5");
        Tab(cut, Music);
        cut.Find("[data-testid='user-rights-music'] .k7-select-text").TextContent.Should().Contain("RightMusicAlbum");
        _dialog.DidNotReceive().Close(Arg.Any<K7DialogResult>());
        Save(cut).IsDefault.Should().BeTrue();
    }

    [Test]
    public void Cancel_ShouldGiveNothingBack_AndLeaveWhatTheAccountHasAlone()
    {
        using var ctx = CreateContext();
        var data = Data(policy: new UserMediaRequestPolicyDto { MovieRights = [] });
        var cut = Render(ctx, data);

        cut.Find("[data-testid='user-rights-movies'] input").Change(true);
        cut.Find("[data-testid='user-quota-movie-limit']").Change("0");
        cut.Find("[data-testid='user-requests-cancel']").Click();

        _dialog.Received(1).Cancel();
        _dialog.DidNotReceive().Close(Arg.Any<K7DialogResult>());
        data.Policy.MovieRights.Should().BeEmpty("the dialog edits a copy");
        data.Policy.Quotas.Should().BeEmpty();
    }

    [Test]
    public void ProfileRight_ShouldBeSaved_WhenItDiffersFromTheServer()
    {
        using var ctx = CreateContext();
        var cut = Render(ctx, Data());

        Tab(cut, Advanced);
        cut.Find("[data-testid='user-rights-profile'] input").HasAttribute("checked").Should().BeFalse("the right is off on the server");
        cut.Find("[data-testid='user-rights-profile'] input").Change(true);

        Save(cut).AdvancedRights.Should().Equal(MediaRequestRights.ProfileChoice);
    }

    [Test]
    public void ProfileRight_ShouldFollowTheServer_WhenItIsTheSame()
    {
        using var ctx = CreateContext();
        var cut = Render(ctx, Data(policy: new UserMediaRequestPolicyDto { AdvancedRights = [] })
            with
        { DefaultRights = new MediaRequestRightsDto { Advanced = [MediaRequestRights.ProfileChoice] } });

        Tab(cut, Advanced);
        cut.Find("[data-testid='user-rights-profile'] input").HasAttribute("checked").Should().BeFalse("the account has its own value");
        cut.Find("[data-testid='user-rights-profile'] input").Change(true);

        Save(cut).AdvancedRights.Should().BeNull();
    }

    [Test]
    public void AutoApproval_ShouldBeGrantedForOneKind_ApartFromTheServer()
    {
        using var ctx = CreateContext();
        var cut = Render(ctx, Data() with { DefaultRights = new MediaRequestRightsDto { AutoApproval = [] } });

        cut.Find($"[data-testid='user-rights-auto-{MediaRequestRights.MovieAuto}'] input").HasAttribute("checked").Should().BeFalse();
        cut.Find($"[data-testid='user-rights-auto-{MediaRequestRights.MovieAuto}'] input").Change(true);

        Save(cut).AutoApprovalRights.Should().Equal(MediaRequestRights.MovieAuto);
    }

    [Test]
    public void AutoApproval_ShouldFollowTheServer_WhenItIsTheSame()
    {
        using var ctx = CreateContext();
        var cut = Render(ctx, Data(policy: new UserMediaRequestPolicyDto { AutoApprovalRights = [] })
            with
        { DefaultRights = new MediaRequestRightsDto { AutoApproval = [MediaRequestRights.MovieAuto] } });

        cut.Find($"[data-testid='user-rights-auto-{MediaRequestRights.MovieAuto}'] input").HasAttribute("checked").Should().BeFalse();
        cut.Find($"[data-testid='user-rights-auto-{MediaRequestRights.MovieAuto}'] input").Change(true);

        Save(cut).AutoApprovalRights.Should().BeNull();
    }

    [Test]
    public void MusicKinds_ShouldOpenOnEveryKind_AndKeepOnlyThosePicked()
    {
        using var ctx = CreateContext();
        var cut = Render(ctx, Data());
        Tab(cut, Music);

        cut.FindAll("[data-testid='user-rights-music'] .k7-select-option").Select(o => o.TextContent.Trim())
            .Should().Equal("RightMusicDiscography {0}", "RightMusicAlbum {0}", "RightMusicFollow {0}");
        cut.Find("[data-testid='user-rights-music-kinds'] .k7-select-text").TextContent
            .Should().Contain("RightMusicKindAlbum").And.Contain("RightMusicKindEp").And.Contain("RightMusicKindSingle");
        cut.Find("[data-testid='user-requests-save']").HasAttribute("disabled").Should().BeTrue("every kind is what the server gives");

        Pick(cut, "user-rights-music-kinds", "RightMusicKindSingle {0}");

        Save(cut).MusicRights.Should().Equal(
            MediaRequestRights.MusicAlbum, MediaRequestRights.MusicKindAlbum, MediaRequestRights.MusicKindEp);
    }

    // ---- The buttons follow the fields -------------------------------------------------

    private static bool IsDisabled(IRenderedComponent<AdminUserRequestsDialog> cut, string testId) =>
        cut.Find($"[data-testid='{testId}']").HasAttribute("disabled");

    [Test]
    public void Save_ShouldWaitForAChange_AndStopWaitingWhenItIsUndone()
    {
        using var ctx = CreateContext();
        var cut = Render(ctx, Data());

        IsDisabled(cut, "user-requests-save").Should().BeTrue("nothing differs from what was loaded");

        cut.Find("[data-testid='user-quota-movie-limit']").Change("3");
        IsDisabled(cut, "user-requests-save").Should().BeFalse();

        cut.Find("[data-testid='user-quota-movie-limit']").Change("5");
        IsDisabled(cut, "user-requests-save").Should().BeTrue("the field is back to what was loaded");
    }

    [Test]
    public void Save_ShouldWaitForAChange_OnAnAccountWithValuesOfItsOwn()
    {
        using var ctx = CreateContext();
        var cut = Render(ctx, Data(policy: new UserMediaRequestPolicyDto { MovieRights = [] }));

        IsDisabled(cut, "user-requests-save").Should().BeTrue();
        IsDisabled(cut, "user-requests-reset").Should().BeFalse("the account differs from the server");

        cut.Find("[data-testid='user-requests-reset']").Click();

        IsDisabled(cut, "user-requests-reset").Should().BeTrue("what is shown is the server now");
        IsDisabled(cut, "user-requests-save").Should().BeFalse("following the server again is a change to save");
    }

    [Test]
    public void ResetToServer_ShouldWakeUp_AsSoonAsAFieldDiffersFromTheServer()
    {
        using var ctx = CreateContext();
        var cut = Render(ctx, Data());
        IsDisabled(cut, "user-requests-reset").Should().BeTrue();

        cut.Find("[data-testid='user-rights-movies'] input").Change(false);

        IsDisabled(cut, "user-requests-reset").Should().BeFalse("what is shown differs from the server, saved or not");
    }

    private static AdminUserMediaRequestsDto WithDiscover(AdminUserMediaRequestsDto data, params string[] suggested) =>
        data with { DiscoverEnabled = true, SuggestedDiscoverRights = [.. suggested] };

    private static string DiscoverText(IRenderedComponent<AdminUserRequestsDialog> cut) =>
        cut.Find("[data-testid='user-discover-kinds'] .k7-select-text").TextContent;

    private static void PickDiscover(IRenderedComponent<AdminUserRequestsDialog> cut, string kind) =>
        Pick(cut, "user-discover-kinds", $"{kind} {{0}}");

    [Test]
    public void Render_ShouldOpenOnDiscover_WithEveryKind_ThoseOfTheServerPickedByDefault()
    {
        using var ctx = CreateContext();

        var cut = Render(ctx, WithDiscover(Data(), MediaRequestRights.MovieDiscover, MediaRequestRights.MusicDiscover));

        cut.FindAll("[role=tab]").Select(tab => tab.TextContent.Trim()).Should().Equal(
            "KindDiscover {0}", "KindMovies {0}", "KindSeries {0}", "KindMusic {0}", "KindAdvanced {0}");
        cut.Markup.Should().Contain("DiscoverHint");
        cut.FindAll("[data-testid='user-discover-kinds'] .k7-select-option").Select(o => o.TextContent.Trim())
            .Should().Equal(
                ["KindMovies {0}", "DiscoverKindOffOnServer KindSeries {0}", "KindMusic {0}"],
                "a kind the server does not suggest is offered and says so");
        DiscoverText(cut).Should().Contain("KindMovies").And.Contain("KindMusic").And.NotContain("KindSeries");
        cut.Find("[data-testid='user-requests-reset']").HasAttribute("disabled").Should().BeTrue();
    }

    [Test]
    public void Render_ShouldShowOnlyDiscover_WhenRequestsAreOff()
    {
        using var ctx = CreateContext();

        var cut = Render(ctx, WithDiscover(Data(requestsEnabled: false), MediaRequestRights.MovieDiscover));

        cut.FindAll("[role=tab]").Select(tab => tab.TextContent.Trim()).Should().Equal("KindDiscover {0}");
        cut.FindAll("[data-testid='user-requests-movies']").Should().BeEmpty();
    }

    [Test]
    public void Save_ShouldHideAKindOfDiscover_AndKeepTheKindTheServerDoesNotSuggest()
    {
        using var ctx = CreateContext();
        var cut = Render(ctx, WithDiscover(
            Data(policy: new UserMediaRequestPolicyDto { DiscoverRights = [MediaRequestRights.MovieDiscover, MediaRequestRights.MusicDiscover] }),
            MediaRequestRights.MovieDiscover, MediaRequestRights.SerieDiscover));

        DiscoverText(cut).Should().Contain("KindMovies").And.Contain("KindMusic").And.NotContain("KindSeries");
        PickDiscover(cut, "KindMovies");

        Save(cut).DiscoverRights.Should().Equal([MediaRequestRights.MusicDiscover],
            "music was given to this account alone and stays");
    }

    [Test]
    public void Save_ShouldGiveAKindTheServerDoesNotSuggest_ToThisAccountAlone()
    {
        using var ctx = CreateContext();
        var cut = Render(ctx, WithDiscover(Data(), MediaRequestRights.MovieDiscover, MediaRequestRights.SerieDiscover));

        PickDiscover(cut, "DiscoverKindOffOnServer KindMusic");

        var policy = Save(cut);
        policy.DiscoverRights.Should().Equal(
            MediaRequestRights.MovieDiscover, MediaRequestRights.SerieDiscover, MediaRequestRights.MusicDiscover);
        policy.IsDefault.Should().BeFalse();
    }

    [Test]
    public void Save_ShouldFollowTheServer_WhenTheKindsAreThoseItSuggests()
    {
        using var ctx = CreateContext();
        var cut = Render(ctx, WithDiscover(
            Data(policy: new UserMediaRequestPolicyDto { DiscoverRights = [MediaRequestRights.MovieDiscover, MediaRequestRights.MusicDiscover] }),
            MediaRequestRights.MovieDiscover));

        PickDiscover(cut, "DiscoverKindOffOnServer KindMusic");

        Save(cut).DiscoverRights.Should().BeNull("only what the server suggests is left");
    }

    [Test]
    public void Render_ShouldOfferTheKinds_WhenTheServerSuggestsNone()
    {
        using var ctx = CreateContext();

        var cut = Render(ctx, WithDiscover(Data(requestsEnabled: false)));

        cut.FindAll("[role=tab]").Select(tab => tab.TextContent.Trim()).Should().Equal("KindDiscover {0}");
        DiscoverText(cut).Should().Contain("DiscoverKindsNone");
        cut.FindAll("[data-testid='user-discover-kinds'] .k7-select-option").Should().HaveCount(3);
    }

    [Test]
    public void Render_ShouldNotShowDiscover_WhenItsPageIsOff()
    {
        using var ctx = CreateContext();

        var cut = Render(ctx, Data() with { SuggestedDiscoverRights = [] });

        cut.FindAll("[role=tab]").Select(tab => tab.TextContent.Trim()).Should().NotContain("KindDiscover {0}");
    }

    [Test]
    public void Save_ShouldFollowTheServerAgain_WhenEveryKindOfDiscoverIsBack()
    {
        using var ctx = CreateContext();
        var cut = Render(ctx, WithDiscover(
            Data(policy: new UserMediaRequestPolicyDto { DiscoverRights = [MediaRequestRights.MovieDiscover, MediaRequestRights.SerieDiscover] }),
            MediaRequestRights.MovieDiscover, MediaRequestRights.SerieDiscover, MediaRequestRights.MusicDiscover));

        cut.Find("[data-testid='user-requests-reset']").HasAttribute("disabled").Should().BeFalse();
        PickDiscover(cut, "KindMusic");

        var policy = Save(cut);
        policy.DiscoverRights.Should().BeNull();
        policy.IsDefault.Should().BeTrue();
    }

    [Test]
    public void ResetToServer_ShouldShowTheKindsOfTheServerAgain()
    {
        using var ctx = CreateContext();
        var cut = Render(ctx, WithDiscover(
            Data(policy: new UserMediaRequestPolicyDto { DiscoverRights = [] }),
            MediaRequestRights.MovieDiscover, MediaRequestRights.MusicDiscover));

        DiscoverText(cut).Should().Contain("DiscoverKindsNone");
        cut.Find("[data-testid='user-requests-reset']").Click();

        DiscoverText(cut).Should().Contain("KindMovies").And.Contain("KindMusic");
        Save(cut).DiscoverRights.Should().BeNull();
    }
}
