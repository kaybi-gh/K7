using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Pages;

[TestFixture]
public class AdminMediaServicesPanelTests
{
    private const string Row = "[data-testid='media-service']";
    private const string Url = "[data-testid='media-service-url']";
    private const string ApiKey = "[data-testid='media-service-key']";
    private const string Save = "[data-testid='media-service-save']";
    private const string Test = "[data-testid='media-service-test']";

    private IDiscoveryService _discovery = null!;
    private IK7DialogService _dialogs = null!;
    private IK7Snackbar _snackbar = null!;
    private DiscoverySettingsDto? _saved;

    private BunitContext CreateContext(DiscoverySettingsDto settings)
    {
        var ctx = new BunitContext();

        _saved = null;
        _discovery = Substitute.For<IDiscoveryService>();
        // Like the server: what is saved is what is read next, and no key comes back.
        var current = settings;
        _discovery.GetDiscoverySettingsAsync(Arg.Any<CancellationToken>()).Returns(_ => current);
        _discovery.UpdateDiscoverySettingsAsync(
                Arg.Do<DiscoverySettingsDto>(saved =>
                {
                    _saved = saved;
                    current = saved with { Services = [.. saved.Services.Select(service => service with { ApiKey = "", HasApiKey = true })] };
                }),
                Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);
        // Like the server: deleting a service removes the destinations that named it.
        _discovery.GetRequestDestinationsAsync(Arg.Any<CancellationToken>()).Returns(_ => new AdminRequestDestinationsDto
        {
            Libraries = [.. Libraries().Where(l => current.Services.Any(s => s.Id == l.Destination!.ServiceId))]
        });
        ctx.Services.AddSingleton(_discovery);

        _dialogs = Substitute.For<IK7DialogService>();
        ctx.Services.AddSingleton(_dialogs);

        _snackbar = Substitute.For<IK7Snackbar>();
        ctx.Services.AddSingleton(_snackbar);

        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        AddLocalizer<AdminMediaServicesPanel>(ctx);
        AddLocalizer<SharedResource>(ctx);
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        return ctx;
    }

    /// <summary>Each key is its own text, followed by its first argument (two for a few) so a formatted value stays visible.</summary>
    private static void AddLocalizer<T>(BunitContext ctx)
    {
        var localizer = Substitute.For<IStringLocalizer<T>>();
        localizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), $"{call.Arg<string>()} {{0}}"));
        foreach (var twoValues in new[] { "TestSuccessVersion", "DeleteMessageUsed" })
            localizer[twoValues].Returns(new LocalizedString(twoValues, $"{twoValues} {{0}} {{1}}"));
        foreach (var plain in new[] { "Unused" })
            localizer[plain].Returns(new LocalizedString(plain, plain));
        ctx.Services.AddSingleton(localizer);
    }

    private static MediaServiceDto Service(string id, string kind, string name, string baseUrl) =>
        new() { Id = id, Kind = kind, Name = name, BaseUrl = baseUrl, HasApiKey = true };

    private static DiscoverySettingsDto Settings() => new()
    {
        RequestsEnabled = true,
        MovieQuotaLimit = 5,
        Services =
        [
            Service("radarr", MediaServiceKinds.Radarr, "Radarr", "http://radarr:7878"),
            Service("radarr-2", MediaServiceKinds.Radarr, "Radarr 4K", "http://radarr-4k:7878"),
            Service("sonarr", MediaServiceKinds.Sonarr, "Sonarr", "http://sonarr:8989")
        ]
    };

    private static List<AdminDestinationLibraryDto> Libraries() =>
    [
        Linked("Films 4K", LibraryMediaType.Movie, "radarr-2"),
        Linked("Kids 4K", LibraryMediaType.Movie, "radarr-2"),
        Linked("Shows", LibraryMediaType.Serie, "sonarr")
    ];

    private static AdminDestinationLibraryDto Linked(string title, LibraryMediaType type, string serviceId)
    {
        var id = Guid.NewGuid();
        return new AdminDestinationLibraryDto
        {
            LibraryId = id,
            Title = title,
            MediaType = type,
            Destination = new LibraryDestinationDto { LibraryId = id, ServiceId = serviceId, RootFolderPath = "/media", QualityProfileId = 1 }
        };
    }

    private static IRenderedComponent<AdminMediaServicesPanel> RenderOpen(BunitContext ctx, string? itemKey = null) =>
        ctx.Render<AdminMediaServicesPanel>(p => p.Add(c => c.ItemKey, itemKey));

    private void ConfirmReturns(K7DialogResult result)
    {
        var reference = Substitute.For<IK7DialogReference>();
        reference.Result.Returns(Task.FromResult(result));
        _dialogs.ShowAsync<K7MessageBoxDialog>(Arg.Any<string>(), Arg.Any<K7DialogParameters?>(), Arg.Any<K7DialogOptions?>())
            .Returns(reference);
    }

    [Test]
    public void List_ShouldShowEachServiceWithTheRequestsItReceives()
    {
        using var ctx = CreateContext(Settings());

        var cut = RenderOpen(ctx);

        var rows = cut.FindAll(Row);
        rows.Select(row => row.QuerySelector(".k7-entity-row__title")!.TextContent.Trim()).Should().Equal("Radarr", "Radarr 4K", "Sonarr");
        rows[0].QuerySelector(".k7-entity-row__subtitle")!.TextContent.Should().Be("Radarr - http://radarr:7878");
        rows[0].QuerySelector(".k7-entity-row__trailing")!.TextContent.Trim().Should().Be("Unused");
        rows[1].QuerySelectorAll(".k7-entity-row__trailing .k7-chip").Select(c => c.TextContent.Trim()).Should().Equal("Films 4K", "Kids 4K");
        rows[2].QuerySelector(".k7-entity-row__trailing")!.TextContent.Trim().Should().Be("Shows");
        rows.Select(row => row.QuerySelector("a")!.GetAttribute("href")).Should().Equal(
            "/admin/media-services/radarr", "/admin/media-services/radarr-2", "/admin/media-services/sonarr");
    }

    [Test]
    public void List_ShouldStandAloneOnNarrowScreens_WhenTheAddressNamesNoService()
    {
        using var ctx = CreateContext(Settings());

        var cut = RenderOpen(ctx);

        // Wide screens still show the first sheet beside the list.
        cut.Find(".k7-settings-split").ClassList.Should().NotContain("k7-settings-split--detail-open");
        cut.Find(Url).GetAttribute("value").Should().Be("http://radarr:7878");
    }

    [Test]
    public void Empty_ShouldOfferToAddAService_WhenNoneIsSetUp()
    {
        using var ctx = CreateContext(new DiscoverySettingsDto());

        var cut = RenderOpen(ctx);

        cut.FindAll("[data-testid='media-services-empty']").Should().ContainSingle();
        cut.Find("[data-testid='media-services-add']").GetAttribute("href").Should().Be("/admin/media-services/new");
        cut.FindAll(".k7-settings-split").Should().BeEmpty();
    }

    [Test]
    public void Load_ShouldShowNoListAndAnError_WhenTheServerFails()
    {
        using var ctx = CreateContext(Settings());
        _discovery.GetDiscoverySettingsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromException<DiscoverySettingsDto>(new InvalidOperationException("boom")));

        var cut = RenderOpen(ctx);

        cut.FindAll(Row).Should().BeEmpty();
        cut.FindAll("[data-testid='media-services-add']").Should().BeEmpty();
        _snackbar.Received(1).Add(Arg.Is<string>(message => message.Contains("boom")), K7Severity.Error, Arg.Any<string?>());
    }

    [Test]
    public void Sheet_ShouldShowTheServiceFromTheAddress_WithItsUseAndTheImportAddress()
    {
        using var ctx = CreateContext(Settings());

        var cut = RenderOpen(ctx, "radarr-2");

        cut.Find(".k7-settings-split").ClassList.Should().Contain("k7-settings-split--detail-open");
        cut.Find(".k7-settings-split__title").TextContent.Should().Contain("Radarr 4K");
        cut.Find("[data-testid='media-service-name']").GetAttribute("value").Should().Be("Radarr 4K");
        cut.Find(Url).GetAttribute("value").Should().Be("http://radarr-4k:7878");
        cut.Find(ApiKey).GetAttribute("type").Should().Be("password");
        cut.Find("[data-testid='media-service-uses']").TextContent.Trim().Should().Be("Films 4K, Kids 4K");
        cut.FindAll("[data-testid='media-service-kind']").Should().BeEmpty("the kind of a service is chosen once");
        cut.Find("[data-testid='media-service-webhook-url']").GetAttribute("value")
            .Should().EndWith("/api/media-requests/import-notifications");
        cut.Find("[data-testid='media-service-webhook']").InnerHtml.Should().Contain("X-Api-Key");
        cut.Find(Save).HasAttribute("disabled").Should().BeTrue("nothing changed yet");
    }

    [Test]
    public void Sheet_ShouldStartOver_WhenAnotherServiceIsOpened()
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderOpen(ctx, "radarr");
        cut.Find(Url).Input("http://changed");

        cut.Render(p => p.Add(c => c.ItemKey, "sonarr"));
        cut.Find(Url).GetAttribute("value").Should().Be("http://sonarr:8989");

        cut.Render(p => p.Add(c => c.ItemKey, "radarr"));
        cut.Find(Url).GetAttribute("value").Should().Be("http://radarr:7878");
    }

    [Test]
    public void Save_ShouldSendTheEditedService_AndLeaveTheRestAsItWas()
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderOpen(ctx, "radarr");

        cut.Find("[data-testid='media-service-name']").Input("  Main  ");
        cut.Find(Url).Input(" http://radarr.lan:7878/ ");
        cut.Find(ApiKey).Input(" new-key ");
        cut.Find(Save).Click();

        _saved.Should().NotBeNull();
        _saved!.Services.Should().Equal(
            new MediaServiceDto { Id = "radarr", Kind = MediaServiceKinds.Radarr, Name = "Main", BaseUrl = "http://radarr.lan:7878", ApiKey = "new-key", HasApiKey = true },
            Settings().Services[1],
            Settings().Services[2]);
        _saved.MovieQuotaLimit.Should().Be(5);
        _saved.RequestsEnabled.Should().BeTrue();
        cut.Find(Save).HasAttribute("disabled").Should().BeTrue();
        cut.FindAll(Row)[0].QuerySelector(".k7-entity-row__title")!.TextContent.Trim().Should().Be("Main");
    }

    [TestCase("ftp://radarr", "key")]
    [TestCase("radarr", "key")]
    [TestCase("http://radarr.lan:7878", " ")]
    public void Save_ShouldBeDisabled_WhenTheAddressIsNotHttpOrTheKeyIsMissing(string url, string key)
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderOpen(ctx, "radarr");

        cut.Find(Url).Input(url);
        cut.Find(ApiKey).Input(key);

        cut.Find(Save).HasAttribute("disabled").Should().BeTrue();
        cut.Find(Test).HasAttribute("disabled").Should().BeTrue();
    }

    [Test]
    public void Save_ShouldKeepTheEdits_WhenTheServerRefuses()
    {
        using var ctx = CreateContext(Settings());
        _discovery.UpdateDiscoverySettingsAsync(Arg.Any<DiscoverySettingsDto>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("refused")));
        var cut = RenderOpen(ctx, "radarr");

        cut.Find(Url).Input("http://radarr.lan:7878");
        cut.Find(ApiKey).Input("new-key");
        cut.Find(Save).Click();

        cut.Find(Url).GetAttribute("value").Should().Be("http://radarr.lan:7878");
        cut.Find(ApiKey).GetAttribute("value").Should().Be("new-key");
        cut.Find(Save).HasAttribute("disabled").Should().BeFalse();
        cut.FindAll(Row)[0].QuerySelector(".k7-entity-row__subtitle")!.TextContent.Should().Contain("http://radarr:7878");
        _snackbar.Received(1).Add(Arg.Is<string>(message => message.Contains("refused")), K7Severity.Error, Arg.Any<string?>());
    }

    [Test]
    public void Cancel_ShouldBringBackTheSavedService()
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderOpen(ctx, "radarr");
        cut.FindAll("[data-testid='media-service-reset']").Should().BeEmpty();
        cut.Find(Url).Input("http://changed");

        cut.Find("[data-testid='media-service-reset']").Click();

        cut.Find(Url).GetAttribute("value").Should().Be("http://radarr:7878");
        _saved.Should().BeNull();
    }

    [Test]
    public void New_ShouldAddAServiceNamedAfterItsKind_WithAnIdNoOtherHas()
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderOpen(ctx, AdminMediaServicesPanel.NewKey);

        cut.Find(".k7-settings-split__title").TextContent.Should().Contain("NewTitle");
        cut.FindAll("[data-testid='media-service-webhook']").Should().BeEmpty();
        cut.Find(Save).HasAttribute("disabled").Should().BeTrue();
        cut.Find(Url).Input("http://radarr-kids:7878");
        cut.Find(ApiKey).Input("kids-key");
        cut.Find(Save).Click();

        _saved!.Services.Should().HaveCount(4);
        _saved.Services[3].Should().Be(new MediaServiceDto
        {
            Id = "radarr-3",
            Kind = MediaServiceKinds.Radarr,
            Name = "Radarr",
            BaseUrl = "http://radarr-kids:7878",
            ApiKey = "kids-key",
            HasApiKey = true
        });
        ctx.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/admin/media-services/radarr-3");
    }

    [Test]
    public void New_ShouldLetTheKindBeChosen_AmongTheKnownKinds()
    {
        using var ctx = CreateContext(new DiscoverySettingsDto());
        var cut = RenderOpen(ctx, AdminMediaServicesPanel.NewKey);

        var kinds = cut.FindAll("[data-testid='media-service-kind'] .k7-select-option");
        kinds.Select(kind => kind.TextContent.Trim()).Should().Equal("Radarr", "Sonarr", "Lidarr");
        kinds[1].Click();
        cut.Find(Url).GetAttribute("placeholder").Should().Be("http://sonarr:8989");
        cut.Find(Url).Input("http://sonarr:8989");
        cut.Find(ApiKey).Input("key");
        cut.Find(Save).Click();

        _saved!.Services.Should().ContainSingle().Which.Should().Be(
            new MediaServiceDto { Id = "sonarr", Kind = MediaServiceKinds.Sonarr, Name = "Sonarr", BaseUrl = "http://sonarr:8989", ApiKey = "key", HasApiKey = true });
    }

    [Test]
    public void TestConnection_ShouldTryTheAddressAndKeyBeingEdited_AndSayTheVersion()
    {
        using var ctx = CreateContext(Settings());
        _discovery.GetArrConnectionOptionsAsync(Arg.Any<ArrConnectionRequest>(), Arg.Any<CancellationToken>())
            .Returns(new ArrConnectionResultDto { Success = true, Version = "5.14.0" });
        var cut = RenderOpen(ctx, "radarr");
        cut.Find(Url).Input("http://radarr.lan:7878");
        cut.Find(ApiKey).Input("new-key");

        cut.Find(Test).Click();

        _discovery.Received(1).GetArrConnectionOptionsAsync(
            Arg.Is<ArrConnectionRequest>(request => request.BaseUrl == "http://radarr.lan:7878" && request.ApiKey == "new-key"),
            Arg.Any<CancellationToken>());
        cut.Find("[data-testid='media-service-result']").TextContent.Should().Contain("TestSuccessVersion Radarr 5.14.0");
        _saved.Should().BeNull("a test saves nothing");

        // The answer was about that address: it goes away when the address changes.
        cut.Find(Url).Input("http://elsewhere");
        cut.FindAll("[data-testid='media-service-result']").Should().BeEmpty();
    }

    [Test]
    public void TestConnection_ShouldShowTheError_WhenTheServiceRefuses()
    {
        using var ctx = CreateContext(Settings());
        _discovery.GetArrConnectionOptionsAsync(Arg.Any<ArrConnectionRequest>(), Arg.Any<CancellationToken>())
            .Returns(new ArrConnectionResultDto { Success = false, Error = "Unauthorized" });
        var cut = RenderOpen(ctx, "radarr");

        cut.Find(Test).Click();

        cut.Find("[data-testid='media-service-result']").TextContent.Should().Contain("TestFailed Unauthorized");
    }

    [Test]
    public void Delete_ShouldNameTheLibrariesThatLoseTheirDestination_AndRemoveTheService_WhenConfirmed()
    {
        using var ctx = CreateContext(Settings());
        ConfirmReturns(K7DialogResult.Ok<bool?>(true));
        var cut = RenderOpen(ctx, "radarr-2");

        cut.Find(".media-service-delete").Click();

        _dialogs.Received(1).ShowAsync<K7MessageBoxDialog>(
            Arg.Any<string>(),
            Arg.Is<K7DialogParameters?>(p => p != null && Equals(p["Message"], "DeleteMessageUsed Radarr 4K Films 4K, Kids 4K")),
            Arg.Any<K7DialogOptions?>());
        _saved!.Services.Select(service => service.Id).Should().Equal("radarr", "sonarr");
        cut.FindAll("[data-testid='media-service']")[1].QuerySelector(".k7-entity-row__trailing")!.TextContent.Trim().Should().Be("Shows");
        ctx.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/admin/media-services");
        cut.FindAll(Row).Should().HaveCount(2);
    }

    [Test]
    public void Delete_ShouldKeepTheService_WhenNotConfirmed()
    {
        using var ctx = CreateContext(Settings());
        ConfirmReturns(K7DialogResult.Cancel());
        var cut = RenderOpen(ctx, "radarr-2");

        cut.Find(".media-service-delete").Click();

        _saved.Should().BeNull();
        cut.FindAll(Row).Should().HaveCount(3);
    }

    [Test]
    public void ChooseUse_ShouldOpenTheGroupOfSettingsOfTheKindOfTitleTheServiceTakes()
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderOpen(ctx, "sonarr");

        cut.Find(".media-service-route").Click();

        ctx.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/admin/requests/settings/series");
    }

    [Test]
    public void Sheet_ShouldNeverHoldTheKeyOfASavedService_AndSayOneIsKept()
    {
        using var ctx = CreateContext(Settings());

        var cut = RenderOpen(ctx, "radarr");

        cut.Find(ApiKey).GetAttribute("value").Should().BeNullOrEmpty();
        cut.Find(ApiKey).GetAttribute("placeholder").Should().Contain("ApiKeyKeptPlaceholder");
        cut.Markup.Should().Contain("ApiKeyKept");
        cut.Find(Test).HasAttribute("disabled").Should().BeFalse("the server tests with the key it keeps");
    }

    [Test]
    public void Save_ShouldLeaveTheKeyToTheServer_WhenTheAddressIsTheSame()
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderOpen(ctx, "radarr");

        cut.Find("[data-testid='media-service-name']").Input("Main");
        cut.Find(Save).Click();

        _saved!.Services[0].Should().Be(
            new MediaServiceDto { Id = "radarr", Kind = MediaServiceKinds.Radarr, Name = "Main", BaseUrl = "http://radarr:7878", HasApiKey = true });
    }

    [Test]
    public void Sheet_ShouldAskForTheKeyAgain_WhenTheAddressChanges()
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderOpen(ctx, "radarr");

        cut.Find(Url).Input("http://elsewhere:7878");

        cut.Find(Save).HasAttribute("disabled").Should().BeTrue("a kept key is not handed to another address");
        cut.Find(Test).HasAttribute("disabled").Should().BeTrue();
        cut.Markup.Should().Contain("ApiKeyAgain");

        cut.Find(ApiKey).Input("typed");
        cut.Find(Save).HasAttribute("disabled").Should().BeFalse();
    }

    [Test]
    public void TestConnection_ShouldNameTheService_WhenItsKeyStaysOnTheServer()
    {
        using var ctx = CreateContext(Settings());
        _discovery.GetArrConnectionOptionsAsync(Arg.Any<ArrConnectionRequest>(), Arg.Any<CancellationToken>())
            .Returns(new ArrConnectionResultDto { Success = true });
        var cut = RenderOpen(ctx, "radarr");

        cut.Find(Test).Click();

        _discovery.Received(1).GetArrConnectionOptionsAsync(
            Arg.Is<ArrConnectionRequest>(request =>
                request.BaseUrl == "http://radarr:7878" && request.ApiKey == "" && request.ServiceId == "radarr"),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public void Save_ShouldKeepWhatAnotherPageSavedMeanwhile()
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderOpen(ctx, "radarr");
        _discovery.GetDiscoverySettingsAsync(Arg.Any<CancellationToken>()).Returns(Settings() with { MovieQuotaLimit = 9 });

        cut.Find("[data-testid='media-service-name']").Input("Main");
        cut.Find(Save).Click();

        _saved!.MovieQuotaLimit.Should().Be(9, "the change applies to the settings the server has now");
        _saved.Services[0].Name.Should().Be("Main");
    }
}
