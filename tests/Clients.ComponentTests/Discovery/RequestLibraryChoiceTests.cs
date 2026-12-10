using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components.Discovery;
using K7.Clients.Shared.UI.Pages.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Discovery;

/// <summary>The library a request goes to: chosen among several, imposed, or not asked.</summary>
[TestFixture]
public class RequestLibraryChoiceTests
{
    private static readonly Guid FilmsId = Guid.NewGuid();
    private static readonly Guid UhdId = Guid.NewGuid();

    private IDiscoveryService _service = null!;
    private IK7DialogInstance _dialog = null!;

    [SetUp]
    public void SetUp()
    {
        _service = DiscoveryTestSetup.CreateService();
        _dialog = Substitute.For<IK7DialogInstance>();
    }

    private static IReadOnlyList<RequestDestinationDto> Two() =>
    [
        new() { LibraryId = FilmsId, Title = "Films", IsDefault = true },
        new() { LibraryId = UhdId, Title = "Films 4K" }
    ];

    private static ExternalTitleDetailsDto Movie(IReadOnlyList<RequestDestinationDto> destinations) => new()
    {
        MediaType = MediaType.Movie,
        ExternalId = "603",
        Title = "The Matrix",
        CanRequest = true,
        RequestRights = [MediaRequestRights.MovieRequest],
        Destinations = destinations
    };

    private IRenderedComponent<MediaRequestDialog> RenderDialog(
        BunitContext ctx, IReadOnlyList<RequestDestinationDto> destinations, MediaType mediaType = MediaType.Movie, bool canChooseProfile = false) =>
        ctx.Render<MediaRequestDialog>(p => p
            .AddCascadingValue(_dialog)
            .Add(d => d.MediaType, mediaType)
            .Add(d => d.RequestRights, mediaType == MediaType.Serie ? MediaRequestRights.Series : [MediaRequestRights.MovieRequest])
            .Add(d => d.Seasons, mediaType == MediaType.Serie ? [new ExternalSeasonDto { Number = 1, State = ExternalSeasonState.Absent }] : [])
            .Add(d => d.Destinations, destinations)
            .Add(d => d.CanChooseProfile, canChooseProfile));

    private MediaRequestOptions Sent()
    {
        var call = _dialog.ReceivedCalls().Single(c => c.GetMethodInfo().Name == nameof(IK7DialogInstance.Close));
        return ((MediaRequestChoice)((K7DialogResult)call.GetArguments()[0]!).Data!).Options;
    }

    [Test]
    public void Dialog_ShouldPreselectTheDefaultLibrary_AndSendTheOneChosen()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(_service);
        var cut = RenderDialog(ctx, Two());

        cut.Find("[data-testid='request-library'] .k7-select-text").TextContent.Should().Contain("LibraryDefault", "the default one is preselected");
        cut.FindAll("[data-testid='request-library'] .k7-select-option")
            .Single(o => o.TextContent.Trim() == "Films 4K").Click();
        cut.Find("[data-testid='request-dialog-send']").Click();

        Sent().LibraryId.Should().Be(UhdId);
    }

    [Test]
    public void Dialog_ShouldSayWhereASerieOfTheCatalogGoes_AndAskNothing()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(_service);
        var locked = new RequestDestinationDto { LibraryId = FilmsId, Title = "Shows", LockedReason = RequestDestinationLocks.SerieInCatalog };

        var cut = RenderDialog(ctx, [locked], MediaType.Serie);

        cut.Find("[data-testid='request-library-locked']").TextContent.Should().Contain("LockedSerie");
        cut.FindAll("[data-testid='request-library']").Should().BeEmpty();
    }

    [Test]
    public void Dialog_ShouldAskNoLibrary_WhenThereIsOnlyOne()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(_service);

        var cut = RenderDialog(ctx, [Two()[0]], MediaType.Serie);
        cut.Find("[data-testid='request-season-1']").ParentElement!.Click();
        cut.Find("[data-testid='request-dialog-send']").Click();

        cut.FindAll("[data-testid='request-library']").Should().BeEmpty();
        Sent().LibraryId.Should().BeNull("the server sends it to the only one");
    }

    [Test]
    public void MoviePage_ShouldOpenTheChoiceOfTheLibrary_WhenThereAreSeveral()
    {
        _service.GetExternalTitleAsync(MediaType.Movie, "603", Arg.Any<CancellationToken>()).Returns(Movie(Two()));
        _service.CreateMediaRequestAsync(MediaType.Movie, "603", Arg.Any<MediaRequestOptions>(), Arg.Any<CancellationToken>())
            .Returns(new MediaRequestResult(DiscoveryTestSetup.Request("603", "The Matrix", MediaRequestStatus.Pending), null));
        using var ctx = DiscoveryTestSetup.CreateContext(_service);
        var dialogs = ctx.Services.GetRequiredService<IK7DialogService>();
        var reference = Substitute.For<IK7DialogReference>();
        reference.Result.Returns(K7DialogResult.Ok(new MediaRequestChoice(new MediaRequestOptions { LibraryId = UhdId }, false)));
        dialogs.ShowAsync<MediaRequestDialog>(Arg.Any<string>(), Arg.Any<K7DialogParameters>(), Arg.Any<K7DialogOptions>()).Returns(reference);
        var cut = ctx.Render<ExternalTitlePage>(p => p.Add(page => page.Kind, "movies").Add(page => page.ExternalId, "603"));
        cut.WaitForAssertion(() => cut.Find("[data-testid='external-title-request']"));

        cut.Find("[data-testid='external-title-request']").Click();

        cut.WaitForAssertion(() => _service.Received(1).CreateMediaRequestAsync(
            MediaType.Movie, "603", Arg.Is<MediaRequestOptions>(o => o.LibraryId == UhdId), Arg.Any<CancellationToken>()));
        _service.DidNotReceive().CreateMediaRequestAsync(MediaType.Movie, "603", Arg.Any<CancellationToken>());
    }

    [Test]
    public void MoviePage_ShouldAskInOneClick_WhenThereIsOneLibrary()
    {
        _service.GetExternalTitleAsync(MediaType.Movie, "603", Arg.Any<CancellationToken>()).Returns(Movie([Two()[0]]));
        _service.CreateMediaRequestAsync(MediaType.Movie, "603", Arg.Any<CancellationToken>())
            .Returns(new MediaRequestResult(DiscoveryTestSetup.Request("603", "The Matrix", MediaRequestStatus.Pending), null));
        using var ctx = DiscoveryTestSetup.CreateContext(_service);
        var cut = ctx.Render<ExternalTitlePage>(p => p.Add(page => page.Kind, "movies").Add(page => page.ExternalId, "603"));
        cut.WaitForAssertion(() => cut.Find("[data-testid='external-title-request']"));

        cut.Find("[data-testid='external-title-request']").Click();

        cut.WaitForAssertion(() => _service.Received(1).CreateMediaRequestAsync(MediaType.Movie, "603", Arg.Any<CancellationToken>()));
        ctx.Services.GetRequiredService<IK7DialogService>().DidNotReceive()
            .ShowAsync<MediaRequestDialog>(Arg.Any<string>(), Arg.Any<K7DialogParameters>(), Arg.Any<K7DialogOptions>());
    }

    private void Profiles() =>
        _service.GetDestinationProfilesAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new DestinationProfilesDto
        {
            Success = true,
            Profiles = [new ArrQualityProfileDto { Id = 4, Name = "HD" }, new ArrQualityProfileDto { Id = 9, Name = "UHD" }],
            DefaultProfileId = 4
        });

    [Test]
    public void Dialog_ShouldSendTheProfileChosen_WithTheAdvancedRight()
    {
        Profiles();
        using var ctx = DiscoveryTestSetup.CreateContext(_service);
        var cut = RenderDialog(ctx, [Two()[0]], canChooseProfile: true);

        cut.WaitForAssertion(() => cut.Find("[data-testid='request-profile']"));
        cut.FindAll("[data-testid='request-profile'] .k7-select-option").Single(o => o.TextContent.Trim() == "UHD").Click();
        cut.Find("[data-testid='request-dialog-send']").Click();

        Sent().QualityProfileId.Should().Be(9);
    }

    [Test]
    public void Dialog_ShouldSendNoProfile_WhenTheOneOfTheLibraryStays()
    {
        Profiles();
        using var ctx = DiscoveryTestSetup.CreateContext(_service);
        var cut = RenderDialog(ctx, [Two()[0]], canChooseProfile: true);

        cut.WaitForAssertion(() => cut.Find("[data-testid='request-profile']"));
        cut.Find("[data-testid='request-dialog-send']").Click();

        Sent().QualityProfileId.Should().BeNull();
    }

    [Test]
    public void Dialog_ShouldOfferNoProfile_WithoutTheAdvancedRight()
    {
        Profiles();
        using var ctx = DiscoveryTestSetup.CreateContext(_service);

        var cut = RenderDialog(ctx, Two());

        cut.FindAll("[data-testid='request-profile']").Should().BeEmpty();
        _service.DidNotReceive().GetDestinationProfilesAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }
}
