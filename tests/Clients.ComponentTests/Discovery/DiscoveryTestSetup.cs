using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Clients.ComponentTests.Discovery;

/// <summary>What the discovery pages need to render in a test: the service, and texts that read as their keys.</summary>
internal static class DiscoveryTestSetup
{
    /// <param name="wishes">The account may keep collections, so wishes are offered.</param>
    public static BunitContext CreateContext(IDiscoveryService discovery, IK7Snackbar? snackbar = null, bool wishes = true)
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddSingleton(discovery);
        ctx.Services.AddSingleton(Substitute.For<AuthenticationStateProvider>());
        ctx.Services.AddSingleton<SettingsPageMemory>();
        var featureAccess = Substitute.For<IFeatureAccessService>();
        featureAccess.HasCapabilityAsync(Capability.CanCreatePlaylist).Returns(wishes);
        ctx.Services.AddSingleton(featureAccess);
        ctx.Services.AddSingleton(Substitute.For<ICollectionService>());
        ctx.Services.AddSingleton(snackbar ?? Substitute.For<IK7Snackbar>());
        ctx.Services.AddSingleton(new K7HubClient(NullLogger<K7HubClient>.Instance));
        ctx.Services.AddSingleton<MyRequestsNewsService>();
        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        ctx.Services.AddSingleton(Substitute.For<IDeviceService>());
        ctx.Services.AddSingleton(Substitute.For<IExternalLinkService>());
        ctx.Services.AddSingleton(Substitute.For<IK7DialogService>());
        ctx.Services.AddSingleton(Substitute.For<IAmbientThemeService>());
        ctx.Services.AddSingleton(Substitute.For<IUserPreferencesService>());
        ctx.Services.AddSingleton(Substitute.For<IDeviceStorageService>());
        var filters = Substitute.For<IPageFilterStorage>();
        filters.LoadAsync<MyRequestsFilterState>(default!, default!, default).ReturnsForAnyArgs((MyRequestsFilterState?)null);
        ctx.Services.AddSingleton(filters);
        ctx.Services.AddSingleton(Substitute.For<IAudioPlayerService>());
        ctx.Services.AddSingleton(Substitute.For<IMediaIssueAccess>());
        ctx.Services.AddSingleton(Substitute.For<IMediaCardContextMenuService>());
        ctx.Services.AddSingleton(new ThemeService());
        // Off unless a test turns it on: the pages then render where they are put.
        ctx.Services.AddSingleton<IFeedHubHostService>(new FeedHubHostService());
        ctx.Services.AddSingleton(typeof(IStringLocalizer<>), typeof(EchoLocalizer<>));

        // The card, the carousel, the grid and the hero frame have their own tests: here they
        // only show what they were given.
        ctx.ComponentFactories.Add<MediaCard, MediaCardStub>();
        ctx.ComponentFactories.Add<Carousel, CarouselStub>();
        ctx.ComponentFactories.Add<CarouselItem, CarouselItemStub>();
        ctx.ComponentFactories.Add<K7VirtualGrid<ExternalTitleDto>, BrowseGridStub>();
        ctx.ComponentFactories.AddStub<MediaHeroPoster>();
        ctx.ComponentFactories.AddStub<MediaHeroSkeleton>();
        return ctx;
    }

    public static IDiscoveryService CreateService(
        bool discover = true, bool requests = true, bool issues = false)
    {
        var service = Substitute.For<IDiscoveryService>();
        service.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>()).Returns(new DiscoveryAvailabilityDto
        {
            DiscoverEnabled = discover,
            DiscoverAllowed = discover,
            AllowedDiscoverKinds = discover ? MediaRequestRights.Discover : [],
            DefaultDiscoverKinds = discover ? MediaRequestRights.Discover : [],
            MovieDiscoverEnabled = discover,
            SerieDiscoverEnabled = discover,
            MusicDiscoverEnabled = discover,
            RequestsEnabled = requests,
            IssuesEnabled = issues
        });
        service.GetDiscoveryRowsAsync(Arg.Any<MediaType>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<DiscoveryRowDto>)[]);
        service.GetMusicDiscoveryRowsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<DiscoveryRowDto>)[]);
        service.GetExternalGenresAsync(Arg.Any<MediaType>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<ExternalGenreDto>)[]);
        service.BrowseExternalTitlesAsync(Arg.Any<ExternalBrowseRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => new ExternalBrowsePageDto { Page = call.Arg<ExternalBrowseRequest>().Page });
        service.GetMyMediaRequestsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<MediaRequestDto>)[]);
        service.GetMyMediaIssuesAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<MediaIssueDto>)[]);
        // The page of a server without paging: the whole list, which the page filters itself.
        service.GetMyMediaRequestsPageAsync(default!, default, default, default).ReturnsForAnyArgs(async _ =>
            MediaRequestList.FromWhole(await service.GetMyMediaRequestsAsync(), await service.GetMyMediaIssuesAsync()));
        service.GetMyMediaRequestNewsAsync(Arg.Any<CancellationToken>()).Returns(new MediaRequestNewsDto());
        return service;
    }

    public static ExternalTitleDto Title(string id, string title, MediaRequestStatus? status = null, bool inWishes = false) =>
        new()
        {
            MediaType = MediaType.Movie,
            ExternalId = id,
            Title = title,
            ReleaseYear = 2024,
            RequestStatus = status,
            InWishes = inWishes
        };

    public static MediaRequestDto Request(
        string id, string title, MediaRequestStatus status, MediaRequestProgressDto? progress = null, string? declineReason = null) =>
        new()
        {
            Id = Guid.NewGuid(),
            MediaType = MediaType.Movie,
            ExternalId = id,
            Title = title,
            Status = status,
            RequestedByUserId = Guid.NewGuid(),
            RequestedByName = "Camille",
            Created = DateTimeOffset.UtcNow,
            Progress = progress,
            DeclineReason = declineReason
        };

    /// <summary>Presses the item of a context menu, which the card stub lays out under the card.</summary>
    public static void ClickMenuItem<TComponent>(this IRenderedComponent<TComponent> cut, string text, int cardIndex = 0)
        where TComponent : Microsoft.AspNetCore.Components.IComponent =>
        cut.FindAll(".stub-menu")[cardIndex]
            .QuerySelectorAll("button")
            .First(button => button.TextContent.Trim() == text)
            .Click();

    public static IReadOnlyList<string> MenuItems<TComponent>(this IRenderedComponent<TComponent> cut, int cardIndex = 0)
        where TComponent : Microsoft.AspNetCore.Components.IComponent =>
        [.. cut.FindAll(".stub-menu")[cardIndex].QuerySelectorAll("button").Select(button => button.TextContent.Trim())];
}

/// <summary>Gives every text as its key. A text that takes values shows them after the key.</summary>
internal sealed class EchoLocalizer<T> : IStringLocalizer<T>
{
    private static readonly Dictionary<string, int> _valueCounts = new()
    {
        ["DownloadingPercent"] = 1,
        ["SearchingPercent"] = 1,
        ["WaitingPercent"] = 1,
        ["PausedPercent"] = 1,
        ["Season"] = 1,
        ["SeasonEpisodes"] = 2,
        ["SeasonDownloading"] = 1,
        ["EtaMinutes"] = 1,
        ["EtaHours"] = 2,
        ["Runtime"] = 2,
        ["RowBecauseYouWatched"] = 1,
        ["RowMoreFromPerson"] = 1,
        ["RowBecauseYouLike"] = 1,
        ["NoResults"] = 1,
        ["QuotaRemaining"] = 1,
        ["RequestedBy"] = 1,
        ["DeclinedReason"] = 1,
        ["DeclineReason"] = 1,
        ["SelectedCount"] = 1,
        ["RemoveSelectedSuccess"] = 1,
        ["RemoveSelectedPartial"] = 2,
        ["AlbumsProgress"] = 2,
        ["RowMusicSimilarArtists"] = 1,
        ["RequesterCount"] = 1,
        ["RequestersCount"] = 1
    };

    public LocalizedString this[string name] => new(
        name,
        _valueCounts.TryGetValue(name, out var count)
            ? $"{name}({string.Join(",", Enumerable.Range(0, count).Select(i => $"{{{i}}}"))})"
            : name);

    public LocalizedString this[string name, params object[] arguments] =>
        new(name, $"{name}({string.Join(",", arguments)})");

    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
}
