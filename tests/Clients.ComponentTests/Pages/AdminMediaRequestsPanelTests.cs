using System.Text.Json.Serialization.Metadata;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.Services.Diagnostics;
using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Components.Discovery;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Pages.Admin.Components;
using K7.Clients.Shared.UI.Pages.Admin.Dialogs;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Users;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute.Extensions;

namespace K7.Clients.ComponentTests.Pages;

[TestFixture]
public class AdminMediaRequestsPanelTests
{
    private const string Row = "[data-testid='media-request']";
    private const string Sheet = "[data-testid='media-request-sheet']";
    private const string Approve = ".media-request-approve";
    private const string Decline = ".media-request-decline";
    private const string Delete = ".media-request-delete";
    private const string FiltersToggle = "[data-testid='media-requests-filters-toggle']";

    private IDiscoveryService _discovery = null!;
    private IDiagnosticsService _diagnostics = null!;
    private IDiagnosticReportSaver _saver = null!;
    private IK7DialogService _dialogs = null!;
    private IK7Snackbar _snackbar = null!;
    private IPageFilterStorage _storage = null!;
    private AdminRequestsFilterState? _rememberedFilters;
    private Dictionary<Guid, string> _accounts = [];

    [SetUp]
    public void ForgetTheFilters()
    {
        _rememberedFilters = null;
        _accounts = [];
    }

    private BunitContext CreateContext(AdminMediaRequestsDto data)
    {
        var ctx = new BunitContext();

        _discovery = Substitute.For<IDiscoveryService>();
        _discovery.GetAdminMediaRequestsAsync(Arg.Any<CancellationToken>()).Returns(data);
        // The page of a server without paging: the whole list, which the page filters itself.
        _discovery.GetAdminMediaRequestsPageAsync(default!, default, default, default)
            .ReturnsForAnyArgs(async _ => MediaRequestList.FromWhole(await _discovery.GetAdminMediaRequestsAsync()));
        ctx.Services.AddSingleton(_discovery);

        var users = Substitute.For<IUserAdminService>();
        users.GetUsersAsync().ReturnsForAnyArgs([.. _accounts.Select(a => User(a.Key, a.Value))]);
        ctx.Services.AddSingleton(users);

        _diagnostics = Substitute.For<IDiagnosticsService>();
        ctx.Services.AddSingleton(_diagnostics);
        _saver = Substitute.For<IDiagnosticReportSaver>();
        ctx.Services.AddSingleton(_saver);

        _dialogs = Substitute.For<IK7DialogService>();
        ctx.Services.AddSingleton(_dialogs);

        _storage = Substitute.For<IPageFilterStorage>();
        _storage.LoadAsync<AdminRequestsFilterState>(default!, default!, default).ReturnsForAnyArgs(_ => _rememberedFilters);
        ctx.Services.AddSingleton(_storage);

        _snackbar = Substitute.For<IK7Snackbar>();
        ctx.Services.AddSingleton(_snackbar);

        ctx.Services.AddSingleton(new K7HubClient(NullLogger<K7HubClient>.Instance));
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        AddLocalizer<AdminMediaRequestsPanel>(ctx);
        AddLocalizer<MediaRequestStatusChip>(ctx);
        AddLocalizer<MediaRequestProgress>(ctx);
        AddLocalizer<MediaIssueLabels>(ctx);
        AddLocalizer<MediaIssueDetails>(ctx);
        AddLocalizer<RequestKindChip>(ctx);
        AddLocalizer<RequestApprovalDestination>(ctx);
        AddLocalizer<SharedResource>(ctx);
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        return ctx;
    }

    /// <summary>Each key is its own text, followed by its first argument so a formatted value stays visible.</summary>
    private static void AddLocalizer<T>(BunitContext ctx)
    {
        var localizer = Substitute.For<IStringLocalizer<T>>();
        localizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), $"{call.Arg<string>()} {{0}}"));
        ctx.Services.AddSingleton(localizer);
    }

    private static UserDto User(Guid id, string name) => new()
    {
        Id = id,
        UserName = name,
        Role = Roles.User,
        Created = DateTimeOffset.UnixEpoch,
        IsActive = true,
        IsGuest = false,
        HasPin = false,
        CapabilityOverrides = [],
        LibraryExclusions = [],
        MediaExclusions = []
    };

    private static MediaRequestDto Request(
        MediaRequestStatus status,
        string title = "Dune",
        string? requestedBy = "Alice",
        string externalId = "438631",
        MediaType mediaType = MediaType.Movie,
        Guid? userId = null,
        DateTimeOffset? created = null) => new()
        {
            Id = Guid.NewGuid(),
            MediaType = mediaType,
            ExternalId = externalId,
            Title = title,
            ReleaseYear = 2021,
            Status = status,
            RequestedByUserId = userId ?? Guid.NewGuid(),
            RequestedByName = requestedBy,
            Created = created ?? new DateTimeOffset(2026, 11, 2, 10, 0, 0, TimeSpan.Zero)
        };

    private static WishDemandDto Demand(
        string title,
        string externalId,
        int userCount,
        MediaType mediaType = MediaType.Serie,
        MediaRequestStatus? status = null) => new()
        {
            MediaType = mediaType,
            ExternalId = externalId,
            Title = title,
            ReleaseYear = 2022,
            UserCount = userCount,
            RequestStatus = status
        };

    private static string Key(MediaRequestDto request) => request.Id.ToString("N");

    private static IRenderedComponent<AdminMediaRequestsPanel> RenderOpen(BunitContext ctx, string itemKey) =>
        ctx.Render<AdminMediaRequestsPanel>(p => p.Add(c => c.ItemKey, itemKey));

    private static List<string> RowTitles(IRenderedComponent<AdminMediaRequestsPanel> cut) =>
        [.. cut.FindAll($"{Row} .k7-entity-row__title").Select(title => title.TextContent.Trim())];

    /// <summary>Opens the filters when they are closed, then picks the option of one select whose text holds <paramref name="option"/>.</summary>
    private static void Pick(IRenderedComponent<AdminMediaRequestsPanel> cut, string select, string option)
    {
        if (cut.FindAll("[data-testid='media-requests-filters']").Count == 0)
            cut.Find(FiltersToggle).Click();

        cut.FindAll($"[data-testid='{select}'] .k7-select-option")
            .Single(o => o.TextContent.Trim().StartsWith(option, StringComparison.Ordinal))
            .Click();
    }

    private void DialogReturns<TDialog>(K7DialogResult result)
        where TDialog : ComponentBase
    {
        var reference = Substitute.For<IK7DialogReference>();
        reference.Result.Returns(Task.FromResult(result));
        _dialogs.ShowAsync<TDialog>(Arg.Any<string>(), Arg.Any<K7DialogParameters?>(), Arg.Any<K7DialogOptions?>())
            .Returns(reference);
    }

    [Test]
    public void Render_ShouldShowTitleRequesterAndStatus_WhenThereAreRequests()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Requests = [Request(MediaRequestStatus.Pending)]
        });

        var row = ctx.Render<AdminMediaRequestsPanel>().Find(Row);

        row.TextContent.Should().Contain("Dune (2021)");
        row.TextContent.Should().Contain("Alice");
        row.TextContent.Should().Contain("StatusPending");
        row.TextContent.Should().Contain("TypeMovie");
    }

    [Test]
    public void Render_ShouldShowAnEmptyState_WhenThereIsNothing()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true });

        var cut = ctx.Render<AdminMediaRequestsPanel>();

        cut.FindAll(Row).Should().BeEmpty();
        cut.Find("[data-testid='media-requests-empty']").TextContent.Should().Contain("Empty");
        cut.FindAll("[data-testid='media-requests-disabled']").Should().BeEmpty();
        cut.FindAll(".k7-settings-split").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldSayRequestsAreOffAndLeadToTheirSettings_WhenTheListIsEmptyAndRequestsAreOff()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = false });

        var cut = ctx.Render<AdminMediaRequestsPanel>();

        cut.FindAll("[data-testid='media-requests-empty']").Should().BeEmpty();
        cut.Find("[data-testid='media-requests-disabled']").TextContent.Should().Contain("RequestsDisabled");
        cut.Find("[data-testid='media-requests-enable']").GetAttribute("href").Should().Be("/admin/requests/settings/general");
    }

    [Test]
    public void Render_ShouldSayRequestsAreOff_EvenWhenSomethingIsStored()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = false,
            Requests = [Request(MediaRequestStatus.Approved)],
            Demand = [Demand("Severance", "1396", userCount: 3)]
        });

        var cut = ctx.Render<AdminMediaRequestsPanel>();

        cut.FindAll(Row).Should().BeEmpty();
        cut.Find("[data-testid='media-requests-enable']").Should().NotBeNull();
    }

    [Test]
    public void Header_ShouldLeadToTheSettingsOfTheRequests_WhenThereIsAListOrNot()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto());
        ctx.Render<AdminMediaRequestsPanel>()
            .Find("[data-testid='media-requests-settings']").GetAttribute("href").Should().Be("/admin/requests/settings");

        using var filled = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Requests = [Request(MediaRequestStatus.Pending)] });
        filled.Render<AdminMediaRequestsPanel>()
            .Find("[data-testid='media-requests-settings']").GetAttribute("href").Should().Be("/admin/requests/settings");
    }

    [Test]
    public void Filter_ShouldKeepTheRequestsOfOneAccount_WhenTheAddressNamesIt()
    {
        var alice = Guid.NewGuid();
        _accounts = new() { [alice] = "Alice" };
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Requests =
            [
                Request(MediaRequestStatus.Pending, title: "Dune", requestedBy: "Alice", userId: alice),
                Request(MediaRequestStatus.Pending, title: "Tenet", requestedBy: "Bob", externalId: "577922")
            ],
            Demand = [Demand("Severance", "1396", userCount: 3)]
        });
        ctx.Services.GetRequiredService<NavigationManager>()
            .NavigateTo(AdminMediaRequestsPanel.RequesterHref(alice));

        var cut = ctx.Render<AdminMediaRequestsPanel>();

        RowTitles(cut).Should().Equal("Dune (2021)");
        cut.Find(FiltersToggle).Click();
        cut.Find("[data-testid='media-requests-filter-requester'] .k7-select-text").TextContent.Should().Contain("Alice");
    }

    [Test]
    public void Render_ShouldLinkToTheRequestsOfTheAdministrator_WhenThereIsAListOrNot()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto());
        var empty = ctx.Render<AdminMediaRequestsPanel>();
        empty.Find(".settings-mirror-link").GetAttribute("href").Should().Be("/requests");
        empty.Find(".settings-mirror-link").TextContent.Should().Contain("MyRequestsShortcut");

        using var filled = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Requests = [Request(MediaRequestStatus.Pending)] });
        filled.Render<AdminMediaRequestsPanel>()
            .Find(".settings-mirror-link").GetAttribute("href").Should().Be("/requests");
    }

    [Test]
    public void Render_ShouldMixRequestsAndWishedTitlesInOneList_WhenBothExist()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Requests = [Request(MediaRequestStatus.Pending)],
            Demand =
            [
                Demand("Dune", "438631", userCount: 2, mediaType: MediaType.Movie, status: MediaRequestStatus.Pending),
                Demand("Severance", "1396", userCount: 3)
            ]
        });

        var cut = ctx.Render<AdminMediaRequestsPanel>();

        // The requested title is one line, with the number of accounts that keep it.
        var rows = cut.FindAll(Row);
        rows.Count.Should().Be(2);
        rows[0].TextContent.Should().Contain("Dune (2021)");
        rows[0].TextContent.Should().Contain("StatusPending");
        rows[0].QuerySelector(".k7-entity-row__trailing")!.TextContent.Should().Contain("2");
        rows[1].TextContent.Should().Contain("Severance (2022)");
        rows[1].TextContent.Should().Contain("WishesOnly");
        rows[1].TextContent.Should().Contain("WishCount 3");
        rows[1].TextContent.Should().Contain("TypeSerie");
        cut.FindAll("[data-testid='wish-demand']").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldLinkEachLineToItsSheet_WhenTheListIsShown()
    {
        var request = Request(MediaRequestStatus.Pending);
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Requests = [request],
            Demand = [Demand("Severance", "1396", userCount: 3)]
        });

        var cut = ctx.Render<AdminMediaRequestsPanel>();

        var links = cut.FindAll($"{Row} a").Select(a => a.GetAttribute("href"));
        links.Should().Equal($"/admin/requests/{Key(request)}", "/admin/requests/series-1396");
        cut.Find(".k7-settings-split").ClassList.Should().NotContain("k7-settings-split--detail-open");
    }

    [Test]
    public void Sheet_ShouldShowTheFirstTitle_WhenTheAddressNamesNone()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Requests =
            [
                Request(MediaRequestStatus.Pending, title: "Old", created: DateTimeOffset.UtcNow.AddDays(-5)),
                Request(MediaRequestStatus.Pending, title: "Recent", created: DateTimeOffset.UtcNow.AddDays(-1))
            ]
        });

        var cut = ctx.Render<AdminMediaRequestsPanel>();

        cut.Find(".k7-settings-split__title").TextContent.Should().Contain("Recent");
    }

    [Test]
    public void Sheet_ShouldShowWhoAskedAndHowManyKeepTheTitle_WhenARequestIsOpen()
    {
        var request = Request(MediaRequestStatus.Approved) with { Fulfiller = "Radarr" };
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Requests = [request, Request(MediaRequestStatus.Pending, title: "Arrival", externalId: "329865")],
            Demand = [Demand("Dune", "438631", userCount: 4, mediaType: MediaType.Movie)]
        });

        var cut = RenderOpen(ctx, Key(request));

        cut.Find(".k7-settings-split").ClassList.Should().Contain("k7-settings-split--detail-open");
        cut.Find(".k7-settings-split__title").TextContent.Should().Contain("Dune (2021)");
        var sheet = cut.Find(Sheet).TextContent;
        sheet.Should().Contain("Alice");
        sheet.Should().Contain("Radarr");
        sheet.Should().Contain("StatusApproved");
        cut.Find("[data-testid='media-request-wish-count']").TextContent.Should().Contain("WishCount 4");
    }

    [Test]
    public void Sheet_ShouldShowReasonsAndProgress_WhenTheRequestHasThem()
    {
        var declined = Request(MediaRequestStatus.Declined) with { DeclineReason = "Too long" };
        var failed = Request(MediaRequestStatus.Failed) with { FailureReason = "No release found" };
        var downloading = Request(MediaRequestStatus.Approved) with
        {
            Fulfiller = "Radarr",
            Progress = new MediaRequestProgressDto { State = MediaRequestProgressStates.Downloading, Percent = 42 }
        };
        var data = new AdminMediaRequestsDto { RequestsEnabled = true, Requests = [declined, failed, downloading] };

        using (var ctx = CreateContext(data))
        {
            RenderOpen(ctx, Key(declined))
                .Find("[data-testid='media-request-decline-reason']").TextContent.Should().Contain("Too long");
        }

        using (var ctx = CreateContext(data))
        {
            RenderOpen(ctx, Key(failed))
                .Find("[data-testid='media-request-failure-reason']").TextContent.Should().Contain("No release found");
        }

        using (var ctx = CreateContext(data))
        {
            // The sheet reads the progress again from the server, which may have moved since the list.
            _discovery.GetMediaRequestProgressAsync(downloading.Id, Arg.Any<CancellationToken>())
                .Returns(new MediaRequestProgressDto { State = MediaRequestProgressStates.Downloading, Percent = 64 });

            var cut = RenderOpen(ctx, Key(downloading));

            cut.WaitForAssertion(() =>
                cut.Find("[data-testid='media-request-progress']").TextContent.Should().Contain("DownloadingPercent 64"));
        }
    }

    [TestCase(MediaRequestStatus.Pending, true, true)]
    [TestCase(MediaRequestStatus.Failed, true, true)]
    [TestCase(MediaRequestStatus.Approved, false, true)]
    [TestCase(MediaRequestStatus.Declined, true, false)]
    [TestCase(MediaRequestStatus.Available, false, false)]
    public void Sheet_ShouldOfferTheDecisionsTheStatusAllows_WhenARequestIsOpen(
        MediaRequestStatus status, bool approve, bool decline)
    {
        var request = Request(status);
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Requests = [request] });

        var cut = RenderOpen(ctx, Key(request));

        cut.FindAll(Approve).Count.Should().Be(approve ? 1 : 0);
        cut.FindAll(Decline).Count.Should().Be(decline ? 1 : 0);
        cut.FindAll(Delete).Count.Should().Be(1);
    }

    [Test]
    public void Sheet_ShouldOfferNoDecision_WhenTheTitleIsOnlyWished()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Demand = [Demand("Severance", "1396", userCount: 1)]
        });

        var cut = RenderOpen(ctx, "series-1396");

        cut.Find(Sheet).TextContent.Should().Contain("WishesOnly");
        cut.Find("[data-testid='media-request-wish-count']").TextContent.Should().Contain("WishCountOne");
        cut.FindAll(Approve).Should().BeEmpty();
        cut.FindAll(Decline).Should().BeEmpty();
        cut.FindAll(Delete).Should().BeEmpty();

        cut.Find(".media-request-open").Click();

        ctx.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/discover/series/1396");
    }

    [Test]
    public void Filter_ShouldKeepOneStatus_WhenAStatusIsPicked()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Requests =
            [
                Request(MediaRequestStatus.Pending, title: "Waiting"),
                Request(MediaRequestStatus.Declined, title: "Refused")
            ],
            Demand = [Demand("Severance", "1396", userCount: 3)]
        });
        var cut = ctx.Render<AdminMediaRequestsPanel>();

        Pick(cut, "media-requests-filter-status", "StatusDeclined");

        RowTitles(cut).Should().Equal("Refused (2021)");
    }

    [Test]
    public void Filter_ShouldKeepTheTitlesNobodyAskedFor_WhenWishesOnlyIsPicked()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Requests = [Request(MediaRequestStatus.Pending)],
            Demand =
            [
                Demand("Dune", "438631", userCount: 2, mediaType: MediaType.Movie, status: MediaRequestStatus.Pending),
                Demand("Severance", "1396", userCount: 3)
            ]
        });
        var cut = ctx.Render<AdminMediaRequestsPanel>();

        Pick(cut, "media-requests-filter-status", "WishesOnly");

        RowTitles(cut).Should().Equal("Severance (2022)");
    }

    [Test]
    public void Filter_ShouldKeepOneMediaType_WhenATypeIsPicked()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Requests =
            [
                Request(MediaRequestStatus.Pending, title: "Dune"),
                Request(MediaRequestStatus.Pending, title: "Dark", externalId: "70523", mediaType: MediaType.Serie)
            ],
            Demand = [Demand("Severance", "1396", userCount: 3)]
        });
        var cut = ctx.Render<AdminMediaRequestsPanel>();

        Pick(cut, "media-requests-filter-type", "TypeMovie");

        RowTitles(cut).Should().Equal("Dune (2021)");
    }

    [Test]
    public void Filter_ShouldKeepTheRequestsOfOneMember_WhenARequesterIsPicked()
    {
        var alice = Guid.NewGuid();
        _accounts = new() { [alice] = "Alice", [Guid.NewGuid()] = "Bob" };
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Requests =
            [
                Request(MediaRequestStatus.Pending, title: "Dune", requestedBy: "Alice", userId: alice),
                Request(MediaRequestStatus.Approved, title: "Arrival", requestedBy: "Alice", userId: alice, externalId: "329865"),
                Request(MediaRequestStatus.Pending, title: "Tenet", requestedBy: "Bob", externalId: "577922")
            ],
            Demand = [Demand("Severance", "1396", userCount: 3)]
        });
        var cut = ctx.Render<AdminMediaRequestsPanel>();

        cut.Find(FiltersToggle).Click();
        cut.FindAll("[data-testid='media-requests-filter-requester'] .k7-select-option")
            .Select(o => o.TextContent.Trim()).Should().Equal("AllUsers {0}", "Alice", "Bob");

        Pick(cut, "media-requests-filter-requester", "Alice");

        RowTitles(cut).Should().BeEquivalentTo("Dune (2021)", "Arrival (2021)");
    }

    [Test]
    public void Filter_ShouldKeepTheRecentRequests_WhenAPeriodIsPicked()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Requests =
            [
                Request(MediaRequestStatus.Pending, title: "Recent", created: DateTimeOffset.UtcNow.AddDays(-2)),
                Request(MediaRequestStatus.Pending, title: "Old", created: DateTimeOffset.UtcNow.AddDays(-20))
            ],
            Demand = [Demand("Severance", "1396", userCount: 3)]
        });
        var cut = ctx.Render<AdminMediaRequestsPanel>();

        Pick(cut, "media-requests-filter-period", "PeriodDays 7");
        RowTitles(cut).Should().Equal("Recent (2021)");

        Pick(cut, "media-requests-filter-period", "PeriodDays 30");
        RowTitles(cut).Should().Equal("Recent (2021)", "Old (2021)");
    }

    [Test]
    public void Filter_ShouldShowEverythingAgain_WhenTheFiltersAreReset()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Requests = [Request(MediaRequestStatus.Pending), Request(MediaRequestStatus.Declined, title: "Refused")]
        });
        var cut = ctx.Render<AdminMediaRequestsPanel>();
        cut.Find(FiltersToggle).Click();
        cut.FindAll("[data-testid='media-requests-filters-reset']").Should().BeEmpty();
        Pick(cut, "media-requests-filter-status", "StatusAvailable");
        cut.FindAll(Row).Should().BeEmpty();
        cut.Find("[data-testid='media-requests-list-empty']").TextContent.Should().Contain("NoMatch");

        cut.Find("[data-testid='media-requests-filters-reset']").Click();

        cut.FindAll(Row).Count.Should().Be(2);
    }

    [Test]
    public void Search_ShouldMatchTheTitleOrTheRequester_WhenTextIsTyped()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Requests =
            [
                Request(MediaRequestStatus.Pending, title: "Dune", requestedBy: "Alice"),
                Request(MediaRequestStatus.Pending, title: "Tenet", requestedBy: "Bob", externalId: "577922")
            ],
            Demand = [Demand("Severance", "1396", userCount: 3)]
        });
        var cut = ctx.Render<AdminMediaRequestsPanel>();

        cut.Find("[data-testid='media-requests-search']").Input("sever");
        cut.WaitForAssertion(() => RowTitles(cut).Should().Equal("Severance (2022)"));

        cut.Find("[data-testid='media-requests-search']").Input("bob");
        cut.WaitForAssertion(() => RowTitles(cut).Should().Equal("Tenet (2021)"));
    }

    [Test]
    public void Search_ShouldMatchTheArtistOfAnAlbum_WhenTextIsTyped()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Requests =
            [
                Request(MediaRequestStatus.Pending, title: "Discovery", mediaType: MediaType.MusicAlbum) with { Subtitle = "Daft Punk" },
                Request(MediaRequestStatus.Pending, title: "Tenet", externalId: "577922")
            ]
        });
        var cut = ctx.Render<AdminMediaRequestsPanel>();

        cut.Find("[data-testid='media-requests-search']").Input("daft");

        cut.WaitForAssertion(() => RowTitles(cut).Should().Equal("Discovery (2021)"));
    }

    [Test]
    public void Render_ShouldSayTheServerFailedAndOfferToTryAgain_WhenTheListCannotBeRead()
    {
        var request = Request(MediaRequestStatus.Pending);
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Requests = [request] });
        var answer = new AdminMediaRequestsDto { RequestsEnabled = true, Requests = [request] };
        _discovery.GetAdminMediaRequestsAsync(Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<AdminMediaRequestsDto>(new HttpRequestException("down")), _ => Task.FromResult(answer));

        var cut = ctx.Render<AdminMediaRequestsPanel>();

        cut.Find("[data-testid='media-requests-load-failed']").Should().NotBeNull();
        cut.FindAll("[data-testid='media-requests-empty']").Should().BeEmpty("nobody said there is no request");

        cut.Find("[data-testid='load-retry']").Click();

        cut.WaitForAssertion(() => cut.FindAll(Row).Count.Should().Be(1));
        cut.FindAll("[data-testid='media-requests-load-failed']").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldSayTheListIsCut_WhenTheServerHoldsMoreRequests()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Requests = [Request(MediaRequestStatus.Pending)],
            RequestsTruncated = true
        });

        var cut = ctx.Render<AdminMediaRequestsPanel>();

        cut.Find("[data-testid='media-requests-truncated']").Should().NotBeNull();
    }

    [Test]
    public void Sort_ShouldOrderTheList_WhenAnOrderIsPicked()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Requests =
            [
                Request(MediaRequestStatus.Pending, title: "Old", externalId: "1", created: DateTimeOffset.UtcNow.AddDays(-9)),
                Request(MediaRequestStatus.Pending, title: "Recent", externalId: "2", created: DateTimeOffset.UtcNow.AddDays(-1))
            ],
            Demand =
            [
                Demand("Awaited", "3", userCount: 5),
                Demand("Old", "1", userCount: 2, mediaType: MediaType.Movie)
            ]
        });
        var cut = ctx.Render<AdminMediaRequestsPanel>();

        // Newest request first, the titles nobody asked for last.
        RowTitles(cut).Should().Equal("Recent (2021)", "Old (2021)", "Awaited (2022)");

        Pick(cut, "media-requests-sort", "SortOldest");
        RowTitles(cut).Should().Equal("Old (2021)", "Recent (2021)", "Awaited (2022)");

        Pick(cut, "media-requests-sort", "SortMostWanted");
        RowTitles(cut).Should().Equal("Awaited (2022)", "Old (2021)", "Recent (2021)");

        Pick(cut, "media-requests-sort", "SortTitle");
        RowTitles(cut).Should().Equal("Awaited (2022)", "Old (2021)", "Recent (2021)");
    }

    [Test]
    public void Sort_ShouldPutTheRequestsMostAccountsWaitFor_First()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Requests =
            [
                Request(MediaRequestStatus.Pending, title: "Alone", externalId: "1", created: DateTimeOffset.UtcNow.AddDays(-1)),
                Request(MediaRequestStatus.Pending, title: "Shared", externalId: "2", created: DateTimeOffset.UtcNow.AddDays(-3)) with { RequesterCount = 4 },
                Request(MediaRequestStatus.Pending, title: "Pair", externalId: "3", created: DateTimeOffset.UtcNow.AddDays(-2)) with { RequesterCount = 2 }
            ]
        });
        var cut = ctx.Render<AdminMediaRequestsPanel>();

        RowTitles(cut).Should().Equal("Alone (2021)", "Pair (2021)", "Shared (2021)");
        cut.FindAll("[data-testid='media-request-requester-count']").Select(c => c.TextContent.Trim())
            .Should().Equal("2", "4");

        Pick(cut, "media-requests-sort", "SortMostRequested");

        RowTitles(cut).Should().Equal("Shared (2021)", "Pair (2021)", "Alone (2021)");
    }

    [Test]
    public void Sheet_ShouldNameEveryAccountWaiting_AndWhatAcceptedTheRequest()
    {
        var bob = Guid.NewGuid();
        var request = Request(MediaRequestStatus.Approved, requestedBy: "Alice") with
        {
            RequesterCount = 2,
            Requesters =
            [
                new MediaRequestRequesterDto { UserId = Guid.NewGuid(), Name = "Alice", JoinedAt = DateTimeOffset.UtcNow.AddDays(-2) },
                new MediaRequestRequesterDto { UserId = bob, Name = "Bob", JoinedAt = DateTimeOffset.UtcNow.AddDays(-1) }
            ],
            Approval = MediaRequestApproval.Voice,
            DecidedByName = "Bob",
            DecidedAt = DateTimeOffset.UtcNow
        };
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Requests = [request] });

        var cut = RenderOpen(ctx, Key(request));

        cut.WaitForAssertion(() => cut.Find("[data-testid='media-request-requesters']").TextContent.Trim().Should().Be("Alice, Bob"));
        cut.Find("[data-testid='media-request-approval']").TextContent.Trim().Should().Be("ApprovalVoice Bob");
    }

    [Test]
    public void Filter_ShouldKeepARequest_ForEveryAccountWaitingForIt()
    {
        var bob = Guid.NewGuid();
        var alice = Guid.NewGuid();
        _accounts = new() { [alice] = "Alice", [bob] = "Bob" };
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Requests =
            [
                Request(MediaRequestStatus.Pending, title: "Dune", requestedBy: "Alice", userId: alice) with
                {
                    RequesterCount = 2,
                    Requesters =
                    [
                        new MediaRequestRequesterDto { UserId = alice, Name = "Alice" },
                        new MediaRequestRequesterDto { UserId = bob, Name = "Bob" }
                    ]
                },
                Request(MediaRequestStatus.Pending, title: "Tenet", requestedBy: "Bob", userId: bob, externalId: "577922"),
                Request(MediaRequestStatus.Pending, title: "Heat", requestedBy: "Alice", userId: alice, externalId: "949")
            ]
        });
        var cut = ctx.Render<AdminMediaRequestsPanel>();

        Pick(cut, "media-requests-filter-requester", "Bob");

        RowTitles(cut).Should().BeEquivalentTo("Dune (2021)", "Tenet (2021)");
    }

    [Test]
    public void Approve_ShouldCallTheServiceAndReload_WhenTheRequestIsPending()
    {
        var request = Request(MediaRequestStatus.Pending);
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Requests = [request] });
        var cut = ctx.Render<AdminMediaRequestsPanel>();

        cut.Find(Approve).Click();

        _discovery.Received(1).ApproveMediaRequestAsync(request.Id, Arg.Any<CancellationToken>());
        _discovery.Received(2).GetAdminMediaRequestsAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public void Approve_ShouldShowAnError_WhenTheServiceFails()
    {
        var request = Request(MediaRequestStatus.Pending);
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Requests = [request] });
        _discovery.ApproveMediaRequestAsync(request.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("boom")));
        var cut = ctx.Render<AdminMediaRequestsPanel>();

        cut.Find(Approve).Click();

        _snackbar.Received(1).Add(Arg.Is<string>(message => message.Contains("boom")), K7Severity.Error, Arg.Any<string?>());
        cut.FindAll(Row).Count.Should().Be(1);
    }

    [Test]
    public void Decline_ShouldSendTheReason_WhenTheDialogIsConfirmed()
    {
        var request = Request(MediaRequestStatus.Pending);
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Requests = [request] });
        DialogReturns<DeclineMediaRequestDialog>(K7DialogResult.Ok("Already on another service"));
        var cut = ctx.Render<AdminMediaRequestsPanel>();

        cut.Find(Decline).Click();

        _discovery.Received(1).DeclineMediaRequestAsync(request.Id, "Already on another service", Arg.Any<CancellationToken>());
    }

    [Test]
    public void Decline_ShouldSendNoReason_WhenTheReasonIsLeftEmpty()
    {
        var request = Request(MediaRequestStatus.Pending);
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Requests = [request] });
        DialogReturns<DeclineMediaRequestDialog>(K7DialogResult.Ok(""));
        var cut = ctx.Render<AdminMediaRequestsPanel>();

        cut.Find(Decline).Click();

        _discovery.Received(1).DeclineMediaRequestAsync(request.Id, null, Arg.Any<CancellationToken>());
    }

    [Test]
    public void Decline_ShouldNotCallTheService_WhenTheDialogIsCanceled()
    {
        var request = Request(MediaRequestStatus.Pending);
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Requests = [request] });
        DialogReturns<DeclineMediaRequestDialog>(K7DialogResult.Cancel());
        var cut = ctx.Render<AdminMediaRequestsPanel>();

        cut.Find(Decline).Click();

        _discovery.DidNotReceive().DeclineMediaRequestAsync(Arg.Any<Guid>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Delete_ShouldCallTheServiceAndGoBackToTheList_WhenTheConfirmationIsAccepted()
    {
        var request = Request(MediaRequestStatus.Available);
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Requests = [request] });
        DialogReturns<K7.Clients.Shared.UI.Components.Dialogs.K7MessageBoxDialog>(K7DialogResult.Ok<bool?>(true));
        var cut = RenderOpen(ctx, Key(request));

        cut.Find(Delete).Click();

        _discovery.Received(1).DeleteMediaRequestAsync(request.Id, Arg.Any<CancellationToken>());
        ctx.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/admin/requests");
    }

    [Test]
    public void Sheet_ShouldSayAnArtistIsFollowed_AndStopTheFollow()
    {
        var request = Request(MediaRequestStatus.Available, "Daft Punk", mediaType: MediaType.MusicArtist) with
        {
            FollowNewReleases = true,
            SkipBackCatalog = true
        };
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Requests = [request] });
        var cut = RenderOpen(ctx, Key(request));
        cut.Find("[data-testid='media-request-follow']").TextContent.Should().Contain("FollowUpcomingOnly");

        // Not confirmed: the follow goes on.
        cut.Find(".media-request-unfollow").Click();
        _discovery.DidNotReceive().UnfollowArtistAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());

        DialogReturns<K7.Clients.Shared.UI.Components.Dialogs.K7MessageBoxDialog>(K7DialogResult.Ok<bool?>(true));
        cut.Find(".media-request-unfollow").Click();

        _discovery.Received(1).UnfollowArtistAsync(request.Id, Arg.Any<CancellationToken>());
    }

    [Test]
    public void Sheet_ShouldNotOfferToStopAFollow_ThatWasNotAcceptedYet()
    {
        var request = Request(MediaRequestStatus.Pending, "Daft Punk", mediaType: MediaType.MusicArtist) with { FollowNewReleases = true };
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Requests = [request] });

        var cut = RenderOpen(ctx, Key(request));

        cut.Find("[data-testid='media-request-follow']").TextContent.Should().Contain("FollowOn");
        cut.FindAll(".media-request-unfollow").Should().BeEmpty();
    }

    [Test]
    public void Refresh_ShouldReadTheListAgain_WhenTheButtonIsClicked()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto());
        var cut = ctx.Render<AdminMediaRequestsPanel>();
        _discovery.GetAdminMediaRequestsAsync(Arg.Any<CancellationToken>()).Returns(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Requests = [Request(MediaRequestStatus.Pending, title: "Arrival", requestedBy: "Bob")]
        });

        cut.Find("[data-testid='media-requests-refresh']").Click();

        cut.Find(Row).TextContent.Should().Contain("Arrival");
        cut.Find(Row).TextContent.Should().Contain("Bob");
    }

    private static MediaIssueDto Issue(
        string title = "Arrival",
        MediaIssueStatus status = MediaIssueStatus.Open,
        string? reportedBy = "Bob",
        Guid? userId = null,
        Guid? reportId = null,
        MediaType mediaType = MediaType.Movie) => new()
        {
            Id = Guid.NewGuid(),
            MediaId = Guid.NewGuid(),
            MediaType = mediaType,
            Title = title,
            Category = MediaIssueCatalog.Categories.Audio,
            Problem = MediaIssueCatalog.Problems.AudioOutOfSync,
            TrackLabel = "English - AC3 5.1",
            Comment = "Two seconds late",
            ClientReportId = reportId,
            Status = status,
            ReportedByUserId = userId ?? Guid.NewGuid(),
            ReportedByName = reportedBy,
            Created = new DateTimeOffset(2026, 11, 3, 10, 0, 0, TimeSpan.Zero)
        };

    private static string IssueKey(MediaIssueDto issue) => $"issue-{issue.Id:N}";

    [Test]
    public void Render_ShouldMixRequestsWishesAndProblemsInOneList()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            IssuesEnabled = true,
            Requests = [Request(MediaRequestStatus.Pending)],
            Demand = [Demand("Severance", "1396", userCount: 3)],
            Issues = [Issue()]
        });

        var cut = ctx.Render<AdminMediaRequestsPanel>();

        RowTitles(cut).Should().Equal("Arrival", "Dune (2021)", "Severance (2022)");
        cut.FindAll(Row).Select(row => row.GetAttribute("data-kind")).Should().Equal("problem", "request", "wish");
        var problem = cut.FindAll(Row)[0];
        problem.TextContent.Should().Contain("StatusOpen").And.Contain("ProblemAudioOutOfSync").And.Contain("Bob");
    }

    [Test]
    public void Render_ShouldOpenOnTheFiltersAndTheOrderLastLeftOnTheDevice()
    {
        _rememberedFilters = new(RequestEntryKind.Problem, Sort: MediaRequestsOrderingOption.Title);
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Requests = [Request(MediaRequestStatus.Pending)],
            Issues = [Issue()]
        });

        var cut = ctx.Render<AdminMediaRequestsPanel>();

        RowTitles(cut).Should().Equal("Arrival");
        _storage.DidNotReceiveWithAnyArgs().SaveAsync<AdminRequestsFilterState>(default!, default!, default!, default);
    }

    [Test]
    public void KindFilter_ShouldBeRememberedOnTheDevice_WhenItChanges()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Requests = [Request(MediaRequestStatus.Pending)],
            Issues = [Issue()]
        });
        var cut = ctx.Render<AdminMediaRequestsPanel>();
        _storage.DidNotReceiveWithAnyArgs().SaveAsync<AdminRequestsFilterState>(default!, default!, default!, default);

        Pick(cut, "media-requests-filter-kind", "KindProblem");

        _storage.Received().SaveAsync(
            Arg.Any<string>(),
            new AdminRequestsFilterState(RequestEntryKind.Problem),
            Arg.Any<JsonTypeInfo<AdminRequestsFilterState>>(),
            Arg.Any<CancellationToken>());
        ctx.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("?kind=problem");
    }

    [Test]
    public void RequesterFilter_ShouldNotBeRemembered_WhenAnotherFilterChanges()
    {
        var alice = Guid.NewGuid();
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Requests = [Request(MediaRequestStatus.Pending, userId: alice)]
        });
        ctx.Services.GetRequiredService<NavigationManager>().NavigateTo(AdminMediaRequestsPanel.RequesterHref(alice));
        var cut = ctx.Render<AdminMediaRequestsPanel>();

        Pick(cut, "media-requests-filter-status", "StatusPending");

        _storage.Received().SaveAsync(
            Arg.Any<string>(),
            new AdminRequestsFilterState(Status: MediaRequestStatus.Pending),
            Arg.Any<JsonTypeInfo<AdminRequestsFilterState>>(),
            Arg.Any<CancellationToken>());
        ctx.Services.GetRequiredService<NavigationManager>().Uri.Should().Contain($"requester={alice:N}");
    }

    [Test]
    public void Filter_ShouldBeSentToTheServer_WhenItHasPages()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto());
        var request = Request(MediaRequestStatus.Pending);
        _discovery.Configure().GetAdminMediaRequestsPageAsync(default!, default, default, default).ReturnsForAnyArgs(new MediaRequestsPageDto
        {
            Items = [MediaRequestList.ToEntry(request, demand: null)],
            TotalCount = 1,
            RequestsEnabled = true,
            FilteredByServer = true
        });
        var cut = ctx.Render<AdminMediaRequestsPanel>();

        Pick(cut, "media-requests-filter-status", "StatusDeclined");

        _discovery.Received().GetAdminMediaRequestsPageAsync(
            Arg.Is<MediaRequestsPageRequest>(r => r.Status == MediaRequestStatus.Declined), 1, Arg.Any<int>(), Arg.Any<CancellationToken>());
        cut.FindAll(Row).Count.Should().Be(1, "the server already filtered");
    }

    [Test]
    public void KindFilter_ShouldKeepOnlyTheProblems()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Requests = [Request(MediaRequestStatus.Pending)],
            Demand = [Demand("Severance", "1396", userCount: 3)],
            Issues = [Issue()]
        });
        var cut = ctx.Render<AdminMediaRequestsPanel>();

        Pick(cut, "media-requests-filter-kind", "KindProblem");

        RowTitles(cut).Should().Equal("Arrival");
        cut.FindAll("[data-testid='media-requests-filter-status'] .k7-select-option").Select(o => o.TextContent.Trim())
            .Should().Equal("AllStatuses {0}", "StatusOpen {0}", "StatusResolved {0}", "StatusDismissed {0}");
    }

    [Test]
    public void StatusFilter_ShouldKeepTheProblemsOfOneState()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Requests = [Request(MediaRequestStatus.Pending)],
            Issues = [Issue("Arrival"), Issue("Tenet", MediaIssueStatus.Resolved)]
        });
        var cut = ctx.Render<AdminMediaRequestsPanel>();

        Pick(cut, "media-requests-filter-status", "StatusResolved");

        RowTitles(cut).Should().Equal("Tenet");
    }

    [Test]
    public void RequesterFilter_ShouldKeepTheRequestsAndTheProblemsOfOneAccount()
    {
        var bob = Guid.NewGuid();
        using var ctx = CreateContext(new AdminMediaRequestsDto
        {
            RequestsEnabled = true,
            Requests =
            [
                Request(MediaRequestStatus.Pending, title: "Dune", requestedBy: "Alice"),
                Request(MediaRequestStatus.Pending, title: "Tenet", requestedBy: "Bob", externalId: "577922", userId: bob)
            ],
            Issues = [Issue("Arrival", userId: bob)]
        });
        ctx.Services.GetRequiredService<NavigationManager>().NavigateTo(AdminMediaRequestsPanel.RequesterHref(bob));

        var cut = ctx.Render<AdminMediaRequestsPanel>();

        RowTitles(cut).Should().BeEquivalentTo("Arrival", "Tenet (2021)");
    }

    [Test]
    public void Render_ShouldNotSayEverythingIsOff_WhenOnlyProblemReportsAreOn()
    {
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = false, IssuesEnabled = true });

        var cut = ctx.Render<AdminMediaRequestsPanel>();

        cut.FindAll("[data-testid='media-requests-disabled']").Should().BeEmpty();
        cut.Find("[data-testid='media-requests-empty']").Should().NotBeNull();
    }

    [Test]
    public void ProblemSheet_ShouldShowWhatWasReported_WhoReportedIt_AndTheReport()
    {
        var issue = Issue(reportId: Guid.NewGuid());
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Issues = [issue] });

        var cut = RenderOpen(ctx, IssueKey(issue));

        var sheet = cut.Find("[data-testid='media-issue-sheet']");
        sheet.TextContent.Should().Contain("CategoryAudio").And.Contain("ProblemAudioOutOfSync")
            .And.Contain("English - AC3 5.1").And.Contain("Two seconds late");
        cut.Find("[data-testid='media-issue-reporter']").TextContent.Should().Contain("Bob");
        cut.Find("[data-testid='media-issue-report-link']").GetAttribute("href").Should().Be("/admin/reports");
        cut.FindAll(".media-issue-resolve").Should().HaveCount(1);
        cut.FindAll(".media-issue-dismiss").Should().HaveCount(1);
        cut.FindAll(".media-issue-reopen").Should().BeEmpty("an open problem has nothing to reopen");
    }

    [Test]
    public void ProblemSheet_ShouldOpenTheMediaOfTheCatalog()
    {
        var issue = Issue();
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Issues = [issue] });
        var cut = RenderOpen(ctx, IssueKey(issue));

        cut.Find(".media-issue-open").Click();

        ctx.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith($"/movies/{issue.MediaId}");
    }

    [Test]
    public void Resolve_ShouldSendTheNote()
    {
        var issue = Issue();
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Issues = [issue] });
        DialogReturns<CloseMediaIssueDialog>(K7DialogResult.Ok("File replaced"));
        var cut = RenderOpen(ctx, IssueKey(issue));

        cut.Find(".media-issue-resolve").Click();

        _discovery.Received(1).ResolveMediaIssueAsync(issue.Id, "File replaced", Arg.Any<CancellationToken>());
    }

    [Test]
    public void Dismiss_ShouldSendNoNote_WhenItIsLeftEmpty()
    {
        var issue = Issue();
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Issues = [issue] });
        DialogReturns<CloseMediaIssueDialog>(K7DialogResult.Ok(""));
        var cut = RenderOpen(ctx, IssueKey(issue));

        cut.Find(".media-issue-dismiss").Click();

        _discovery.Received(1).DismissMediaIssueAsync(issue.Id, null, Arg.Any<CancellationToken>());
    }

    [Test]
    public void Dismiss_ShouldDoNothing_WhenTheDialogIsCanceled()
    {
        var issue = Issue();
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Issues = [issue] });
        DialogReturns<CloseMediaIssueDialog>(K7DialogResult.Cancel());
        var cut = RenderOpen(ctx, IssueKey(issue));

        cut.Find(".media-issue-dismiss").Click();

        _discovery.DidNotReceive().DismissMediaIssueAsync(Arg.Any<Guid>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Reopen_ShouldBeOffered_OnceTheProblemIsClosed()
    {
        var issue = Issue(status: MediaIssueStatus.Dismissed) with { ResolutionNote = "Not a problem" };
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Issues = [issue] });
        var cut = RenderOpen(ctx, IssueKey(issue));
        cut.FindAll(".media-issue-resolve").Should().BeEmpty();
        cut.Find("[data-testid='media-issue-note']").TextContent.Should().Be("Not a problem");

        cut.Find(".media-issue-reopen").Click();

        _discovery.Received(1).ReopenMediaIssueAsync(issue.Id, Arg.Any<CancellationToken>());
    }

    [Test]
    public void DeleteProblem_ShouldCallTheServiceAndGoBackToTheList_WhenTheConfirmationIsAccepted()
    {
        var issue = Issue();
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Issues = [issue] });
        DialogReturns<K7.Clients.Shared.UI.Components.Dialogs.K7MessageBoxDialog>(K7DialogResult.Ok<bool?>(true));
        var cut = RenderOpen(ctx, IssueKey(issue));

        cut.Find(".media-issue-delete").Click();

        _discovery.Received(1).DeleteMediaIssueAsync(issue.Id, Arg.Any<CancellationToken>());
        ctx.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/admin/requests");
    }

    [Test]
    public void DownloadReport_ShouldSaveTheArchiveOfTheReport()
    {
        var reportId = Guid.NewGuid();
        var issue = Issue(reportId: reportId);
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Issues = [issue] });
        _diagnostics.DownloadDiagnosticReportAsync(reportId, Arg.Any<CancellationToken>()).Returns([1, 2, 3]);
        var cut = RenderOpen(ctx, IssueKey(issue));

        cut.Find(".media-issue-report").Click();

        _saver.Received(1).SaveAsync(Arg.Is<byte[]>(b => b.Length == 3), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void DownloadReport_ShouldSayTheReportIsGone_WhenTheServerNoLongerHasIt()
    {
        var reportId = Guid.NewGuid();
        var issue = Issue(reportId: reportId);
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Issues = [issue] });
        _diagnostics.DownloadDiagnosticReportAsync(reportId, Arg.Any<CancellationToken>())
            .Returns<byte[]>(_ => throw new HttpRequestException("404"));
        var cut = RenderOpen(ctx, IssueKey(issue));

        cut.Find(".media-issue-report").Click();

        _snackbar.Received(1).Add(Arg.Is<string>(m => m.StartsWith("ReportGone", StringComparison.Ordinal)), K7Severity.Warning, Arg.Any<string?>());
    }

    private static SerieFollowDto SerieFollow(bool active) => new()
    {
        Id = Guid.NewGuid(),
        Kind = SerieFollowKind.Upcoming,
        ExternalId = "1399",
        Title = "Glass Orchard",
        UserId = Guid.NewGuid(),
        UserName = "Alice",
        IsActive = active,
        Created = new DateTimeOffset(2026, 11, 2, 10, 0, 0, TimeSpan.Zero),
        CanStop = true
    };

    [Test]
    public void Render_ShouldSayWhichSeasonsASeriesRequestAsks()
    {
        var seasons = Request(MediaRequestStatus.Pending, "Glass Orchard", mediaType: MediaType.Serie) with { Seasons = [2, 3] };
        var whole = Request(MediaRequestStatus.Pending, "Severance", externalId: "95396", mediaType: MediaType.Serie) with { WholeSeries = true, Created = seasons.Created.AddDays(-1) };
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Requests = [seasons, whole] });

        var cut = RenderOpen(ctx, Key(seasons));

        cut.FindAll(Row)[0].TextContent.Should().Contain("SeasonsList");
        cut.FindAll(Row)[1].TextContent.Should().Contain("WholeSeries");
        cut.Find("[data-testid='media-request-seasons']").TextContent.Should().Contain("SeasonsList");
    }

    [Test]
    public void FollowSheet_ShouldApproveAWaitingFollow_AndStopIt()
    {
        var follow = SerieFollow(active: false);
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, SerieFollows = [follow] });
        var cut = RenderOpen(ctx, $"follow-{follow.Id:N}");
        cut.Find("[data-testid='serie-follow-sheet']");
        cut.Find(Row).TextContent.Should().Contain("FollowUpcoming").And.Contain("FollowChip");

        cut.Find(".serie-follow-approve").Click();
        cut.WaitForAssertion(() => _discovery.Received(1).ApproveSerieFollowAsync(follow.Id, Arg.Any<CancellationToken>()));

        DialogReturns<K7.Clients.Shared.UI.Components.Dialogs.K7MessageBoxDialog>(K7DialogResult.Ok<bool?>(true));
        cut.Find(".serie-follow-stop").Click();
        cut.WaitForAssertion(() => _discovery.Received(1).StopSerieFollowAsync(follow.Id, Arg.Any<CancellationToken>()));
    }

    [Test]
    public void FollowSheet_ShouldNotOfferToApproveAnActiveFollow()
    {
        var follow = SerieFollow(active: true);
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, SerieFollows = [follow] });

        var cut = RenderOpen(ctx, $"follow-{follow.Id:N}");

        cut.FindAll(".serie-follow-approve").Should().BeEmpty();
        cut.Find(".serie-follow-stop");
    }

    private static readonly Guid FilmsId = Guid.NewGuid();
    private static readonly Guid UhdId = Guid.NewGuid();

    private void Destinations()
    {
        static AdminDestinationLibraryDto Linked(Guid id, string title, bool isDefault, int profileId) => new()
        {
            LibraryId = id,
            Title = title,
            MediaType = LibraryMediaType.Movie,
            Destination = new LibraryDestinationDto { LibraryId = id, ServiceId = "radarr", RootFolderPath = "/movies", QualityProfileId = profileId, IsDefault = isDefault }
        };

        _discovery.GetRequestDestinationsAsync(Arg.Any<CancellationToken>()).Returns(new AdminRequestDestinationsDto
        {
            Libraries =
            [
                Linked(FilmsId, "Films", true, 4),
                Linked(UhdId, "Films 4K", false, 9),
                new AdminDestinationLibraryDto { LibraryId = Guid.NewGuid(), Title = "Shorts", MediaType = LibraryMediaType.Movie }
            ]
        });
        _discovery.GetDestinationProfilesAsync(FilmsId, Arg.Any<CancellationToken>()).Returns(new DestinationProfilesDto
        {
            Success = true,
            DefaultProfileId = 4,
            Profiles = [new ArrQualityProfileDto { Id = 4, Name = "HD" }, new ArrQualityProfileDto { Id = 9, Name = "UHD" }]
        });
        _discovery.GetDestinationProfilesAsync(UhdId, Arg.Any<CancellationToken>()).Returns(new DestinationProfilesDto
        {
            Success = true,
            DefaultProfileId = 9,
            Profiles = [new ArrQualityProfileDto { Id = 4, Name = "HD" }, new ArrQualityProfileDto { Id = 9, Name = "UHD" }]
        });
    }

    private static MediaRequestDto Destined(MediaRequestStatus status) => Request(status) with
    {
        DestinationLibraryId = FilmsId,
        DestinationLibraryTitle = "Films",
        QualityProfileId = 4,
        QualityProfileName = "HD"
    };

    [Test]
    public void Sheet_ShouldShowWhereTheRequestGoes_AndOfferOnlyTheLinkedLibraries()
    {
        var request = Destined(MediaRequestStatus.Pending);
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Requests = [request] });
        Destinations();

        var cut = RenderOpen(ctx, Key(request));

        cut.WaitForAssertion(() => cut.Find("[data-testid='approval-destination']"));
        cut.Find("[data-testid='media-request-destination']").TextContent.Should().Be("Films - HD");
        cut.FindAll("[data-testid='approval-destination-library'] .k7-select-option").Select(o => o.TextContent.Trim())
            .Should().Equal("LibraryDefault Films", "Films 4K");
        cut.Find(Row).TextContent.Should().Contain("Films - HD");
    }

    [Test]
    public void Approve_ShouldSendTheLibraryChosen_WhenTheAdministratorChangedIt()
    {
        var request = Destined(MediaRequestStatus.Pending);
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Requests = [request] });
        Destinations();
        var cut = RenderOpen(ctx, Key(request));
        cut.WaitForAssertion(() => cut.Find("[data-testid='approval-destination-profile']"));

        cut.FindAll("[data-testid='approval-destination-library'] .k7-select-option").Single(o => o.TextContent.Trim() == "Films 4K").Click();
        cut.Find(Approve).Click();

        cut.WaitForAssertion(() => _discovery.Received(1).ApproveMediaRequestAsync(
            request.Id, Arg.Is<ApproveMediaRequestRequest>(c => c.LibraryId == UhdId && c.QualityProfileId == null), Arg.Any<CancellationToken>()));
    }

    [Test]
    public void Approve_ShouldSendTheProfileChosen_AndApproveAsIsOtherwise()
    {
        var request = Destined(MediaRequestStatus.Pending);
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Requests = [request] });
        Destinations();
        var cut = RenderOpen(ctx, Key(request));
        cut.WaitForAssertion(() => cut.Find("[data-testid='approval-destination-profile']"));

        cut.FindAll("[data-testid='approval-destination-profile'] .k7-select-option").Single(o => o.TextContent.Trim() == "UHD").Click();
        cut.Find(Approve).Click();

        cut.WaitForAssertion(() => _discovery.Received(1).ApproveMediaRequestAsync(
            request.Id, Arg.Is<ApproveMediaRequestRequest>(c => c.LibraryId == null && c.QualityProfileId == 9), Arg.Any<CancellationToken>()));
        _discovery.DidNotReceive().ApproveMediaRequestAsync(request.Id, Arg.Any<CancellationToken>());
    }

    [Test]
    public void Approve_ShouldKeepTheDestination_WhenNothingChanged()
    {
        var request = Destined(MediaRequestStatus.Pending);
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Requests = [request] });
        Destinations();
        var cut = RenderOpen(ctx, Key(request));
        cut.WaitForAssertion(() => cut.Find("[data-testid='approval-destination-profile']"));

        cut.Find(Approve).Click();

        cut.WaitForAssertion(() => _discovery.Received(1).ApproveMediaRequestAsync(request.Id, Arg.Any<CancellationToken>()));
    }

    [Test]
    public void Sheet_ShouldWarn_WhenTheLibraryOfTheRequestLostItsDestination()
    {
        var request = Destined(MediaRequestStatus.Pending) with { DestinationLibraryId = Guid.NewGuid(), DestinationLibraryTitle = "Old", DestinationMissing = true };
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Requests = [request] });
        Destinations();

        var cut = RenderOpen(ctx, Key(request));

        cut.WaitForAssertion(() => cut.Find("[data-testid='approval-destination-missing']").TextContent.Should().Contain("Old"));
        cut.FindAll("[data-testid='approval-destination-profile']").Should().BeEmpty("no library is chosen yet");
    }

    [Test]
    public void List_ShouldFlagAnApprovedRequestWaitingForADestination_AndOfferToApproveItElsewhere()
    {
        var request = Destined(MediaRequestStatus.Approved) with { DestinationLibraryId = Guid.NewGuid(), DestinationLibraryTitle = "Old", DestinationMissing = true };
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Requests = [request] });
        Destinations();

        var cut = RenderOpen(ctx, Key(request));

        cut.WaitForAssertion(() => cut.Find("[data-testid='media-request-destination-missing-chip']").TextContent.Should().Contain("DestinationMissingChip"));
        cut.Find("[data-testid='approval-destination-missing']").TextContent.Should().Contain("Old");
        cut.FindAll(Approve).Should().ContainSingle("the administrator approves it to another library");
    }

    [Test]
    public void Sheet_ShouldOfferNoChange_OnceTheRequestIsApproved()
    {
        var request = Destined(MediaRequestStatus.Approved);
        using var ctx = CreateContext(new AdminMediaRequestsDto { RequestsEnabled = true, Requests = [request] });
        Destinations();

        var cut = RenderOpen(ctx, Key(request));

        cut.WaitForAssertion(() => cut.Find("[data-testid='media-request-destination']").TextContent.Should().Be("Films - HD"));
        cut.FindAll("[data-testid='approval-destination']").Should().BeEmpty();
    }
}
