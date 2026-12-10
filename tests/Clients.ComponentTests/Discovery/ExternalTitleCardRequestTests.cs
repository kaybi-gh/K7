using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Discovery;

/// <summary>The request entry of the menu of a card: what the server decided in the list, and what a click does.</summary>
[TestFixture]
public class ExternalTitleCardRequestTests
{
    private IDiscoveryService _service = null!;
    private IK7Snackbar _snackbar = null!;

    [SetUp]
    public void SetUp()
    {
        _service = DiscoveryTestSetup.CreateService();
        _snackbar = Substitute.For<IK7Snackbar>();
    }

    private static ExternalTitleDetailsDto Movie(IReadOnlyList<RequestDestinationDto>? destinations = null) => new()
    {
        MediaType = MediaType.Movie,
        ExternalId = "603",
        Title = "The Matrix",
        CanRequest = true,
        RequestRights = [MediaRequestRights.MovieRequest],
        Destinations = destinations ?? []
    };

    private static IRenderedComponent<ExternalTitleCard> RenderCard(
        BunitContext ctx,
        ExternalTitleRequestAction action,
        MediaRequestStatus? status = null,
        Guid? catalogMediaId = null,
        bool requestedByYou = false,
        Guid? joinableRequestId = null) =>
        ctx.Render<ExternalTitleCard>(parameters => parameters
            .Add(card => card.MediaType, MediaType.Movie)
            .Add(card => card.ExternalId, "603")
            .Add(card => card.Title, "The Matrix")
            .Add(card => card.RequestStatus, status)
            .Add(card => card.CatalogMediaId, catalogMediaId)
            .Add(card => card.RequestedByYou, requestedByYou)
            .Add(card => card.RequestAction, action)
            .Add(card => card.JoinableRequestId, joinableRequestId));

    private static AngleSharp.Dom.IElement MenuEntry(IRenderedComponent<ExternalTitleCard> cut, string cssClass) =>
        cut.Find($".stub-menu .{cssClass}");

    [Test]
    public void Menu_ShouldOfferNoRequest_WithoutTheRight()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(_service, _snackbar);

        var cut = RenderCard(ctx, ExternalTitleRequestAction.None);

        cut.MenuItems().Should().Equal("Open");
    }

    [Test]
    public void Menu_ShouldSendAtOnce_AndShowTheNewState_WhenThereIsNothingToChoose()
    {
        _service.GetExternalTitleAsync(MediaType.Movie, "603", Arg.Any<CancellationToken>()).Returns(
            Movie(),
            Movie() with { RequestAction = ExternalTitleRequestAction.State, RequestStatus = MediaRequestStatus.Pending, RequestedByYou = true });
        _service.CreateMediaRequestAsync(MediaType.Movie, "603", Arg.Any<CancellationToken>())
            .Returns(new MediaRequestResult(DiscoveryTestSetup.Request("603", "The Matrix", MediaRequestStatus.Pending), null));
        using var ctx = DiscoveryTestSetup.CreateContext(_service, _snackbar);
        var cut = RenderCard(ctx, ExternalTitleRequestAction.Request);
        cut.MenuItems().Should().Equal("Open", "Request");

        cut.ClickMenuItem("Request");

        cut.WaitForAssertion(() => cut.MenuItems().Should().Equal("Open", "StateRequestedByYou"));
        _service.Received(1).CreateMediaRequestAsync(MediaType.Movie, "603", Arg.Any<CancellationToken>());
        _snackbar.Received(1).Add("RequestSentPending", K7Severity.Success, Arg.Any<string?>());
        ctx.Services.GetRequiredService<IK7DialogService>().DidNotReceive()
            .ShowAsync<MediaRequestDialog>(Arg.Any<string>(), Arg.Any<K7DialogParameters>(), Arg.Any<K7DialogOptions>());
    }

    [Test]
    public void Menu_ShouldOpenTheSameDialogAsThePage_WhenTheAccountChoosesALibrary()
    {
        _service.GetExternalTitleAsync(MediaType.Movie, "603", Arg.Any<CancellationToken>()).Returns(Movie(
        [
            new() { LibraryId = Guid.NewGuid(), Title = "Films", IsDefault = true },
            new() { LibraryId = Guid.NewGuid(), Title = "Films 4K" }
        ]));
        using var ctx = DiscoveryTestSetup.CreateContext(_service, _snackbar);
        var dialogs = ctx.Services.GetRequiredService<IK7DialogService>();
        var reference = Substitute.For<IK7DialogReference>();
        reference.Result.Returns(K7DialogResult.Cancel());
        dialogs.ShowAsync<MediaRequestDialog>(Arg.Any<string>(), Arg.Any<K7DialogParameters>(), Arg.Any<K7DialogOptions>()).Returns(reference);
        var cut = RenderCard(ctx, ExternalTitleRequestAction.Request);

        cut.ClickMenuItem("Request");

        cut.WaitForAssertion(() => dialogs.Received(1)
            .ShowAsync<MediaRequestDialog>(Arg.Any<string>(), Arg.Any<K7DialogParameters>(), Arg.Any<K7DialogOptions>()));
        _service.DidNotReceive().CreateMediaRequestAsync(Arg.Any<MediaType>(), Arg.Any<string>(), Arg.Any<MediaRequestOptions>(), Arg.Any<CancellationToken>());
        _service.DidNotReceive().CreateMediaRequestAsync(Arg.Any<MediaType>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        cut.MenuItems().Should().Equal("Open", "Request");
    }

    [Test]
    public void Menu_ShouldAddTheVoice_OnAPendingRequestOfSomeoneElse()
    {
        var requestId = Guid.NewGuid();
        _service.JoinMediaRequestAsync(requestId, Arg.Any<CancellationToken>())
            .Returns(new MediaRequestResult(DiscoveryTestSetup.Request("603", "The Matrix", MediaRequestStatus.Pending) with { IsOwn = true }, null));
        _service.GetExternalTitleAsync(MediaType.Movie, "603", Arg.Any<CancellationToken>())
            .Returns(Movie() with { RequestAction = ExternalTitleRequestAction.State, RequestStatus = MediaRequestStatus.Pending, RequestedByYou = true });
        using var ctx = DiscoveryTestSetup.CreateContext(_service, _snackbar);
        var cut = RenderCard(ctx, ExternalTitleRequestAction.Join, MediaRequestStatus.Pending, joinableRequestId: requestId);
        cut.MenuItems().Should().Equal("Open", "JoinRequest");

        cut.ClickMenuItem("JoinRequest");

        cut.WaitForAssertion(() => cut.MenuItems().Should().Equal("Open", "StateRequestedByYou"));
        _service.Received(1).JoinMediaRequestAsync(requestId, Arg.Any<CancellationToken>());
        _snackbar.Received(1).Add("JoinedPending", K7Severity.Success, Arg.Any<string?>());
    }

    [Test]
    public void Menu_ShouldOpenThePage_WhenASeriesHasSeveralRequestsToJoin()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(_service, _snackbar);
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();
        var cut = RenderCard(ctx, ExternalTitleRequestAction.Join, MediaRequestStatus.Pending);

        cut.ClickMenuItem("JoinRequest");

        navigation.Uri.Should().EndWith("/discover/movies/603");
        _service.DidNotReceive().JoinMediaRequestAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Menu_ShouldShowTheRequestGreyed_WithTheReason_WhenTheQuotaIsReached()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(_service, _snackbar);

        var cut = RenderCard(ctx, ExternalTitleRequestAction.QuotaReached);

        var entry = MenuEntry(cut, "external-title-card-quota");
        entry.HasAttribute("disabled").Should().BeTrue();
        entry.TextContent.Should().Contain("Request").And.Contain("QuotaReachedHint");
    }

    [TestCase(MediaRequestStatus.Approved, false, false, "StateAccepted")]
    [TestCase(MediaRequestStatus.Pending, true, false, "StateRequestedByYou")]
    [TestCase(MediaRequestStatus.Pending, false, false, "StatePending")]
    [TestCase(MediaRequestStatus.Available, false, true, "OnServer")]
    [TestCase(null, false, true, "OnServer")]
    public void Menu_ShouldShowWhereTheTitleStands_InPlaceOfTheRequest(
        MediaRequestStatus? status, bool requestedByYou, bool onServer, string expected)
    {
        using var ctx = DiscoveryTestSetup.CreateContext(_service, _snackbar);

        var cut = RenderCard(ctx, ExternalTitleRequestAction.State, status, onServer ? Guid.NewGuid() : null, requestedByYou);

        var entry = MenuEntry(cut, "external-title-card-request-state");
        entry.HasAttribute("disabled").Should().BeTrue();
        entry.TextContent.Trim().Should().Be(expected);
        cut.FindAll(".stub-menu .external-title-card-request").Should().BeEmpty();
    }
}
