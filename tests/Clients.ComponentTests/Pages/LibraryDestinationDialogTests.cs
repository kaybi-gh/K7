using K7.Clients.ComponentTests.Discovery;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Pages.Admin.Dialogs;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Pages;

[TestFixture]
public class LibraryDestinationDialogTests
{
    private const string Save = "[data-testid='destination-save']";

    private static readonly Guid LibraryId = Guid.NewGuid();

    private IDiscoveryService _discovery = null!;
    private IK7DialogInstance _dialog = null!;

    private BunitContext CreateContext(ArrConnectionResultDto options)
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        _discovery = Substitute.For<IDiscoveryService>();
        _discovery.GetArrConnectionOptionsAsync(Arg.Any<ArrConnectionRequest>(), Arg.Any<CancellationToken>()).Returns(options);
        ctx.Services.AddSingleton(_discovery);
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        ctx.Services.AddSingleton(typeof(IStringLocalizer<>), typeof(EchoLocalizer<>));
        // Each key is its own text, followed by its arguments so a formatted value stays visible.
        var localizer = Substitute.For<IStringLocalizer<LibraryDestinationDialog>>();
        localizer[Arg.Any<string>()].Returns(call => new LocalizedString(call.Arg<string>(), $"{call.Arg<string>()} {{0}}"));
        foreach (var twoValues in new[] { "Gone", "Unreachable" })
            localizer[twoValues].Returns(new LocalizedString(twoValues, $"{twoValues} {{0}} {{1}}"));
        ctx.Services.AddSingleton(localizer);
        _dialog = Substitute.For<IK7DialogInstance>();
        return ctx;
    }

    private static readonly MediaServiceDto Radarr = new() { Id = "radarr", Kind = MediaServiceKinds.Radarr, Name = "Radarr", BaseUrl = "http://radarr:7878", HasApiKey = true };
    private static readonly MediaServiceDto Radarr4K = new() { Id = "radarr-2", Kind = MediaServiceKinds.Radarr, Name = "Radarr 4K", BaseUrl = "http://radarr-4k:7878", HasApiKey = true };
    private static readonly MediaServiceDto Sonarr = new() { Id = "sonarr", Kind = MediaServiceKinds.Sonarr, Name = "Sonarr", BaseUrl = "http://sonarr:8989", HasApiKey = true };

    private static ArrConnectionResultDto Listed() => new()
    {
        Success = true,
        QualityProfiles = [new ArrQualityProfileDto { Id = 4, Name = "HD-1080p" }, new ArrQualityProfileDto { Id = 6, Name = "Ultra-HD" }],
        RootFolders = ["/media/movies", "/media/movies-4k"]
    };

    private static AdminDestinationLibraryDto Library(LibraryDestinationDto? destination = null, LibraryMediaType type = LibraryMediaType.Movie) =>
        new() { LibraryId = LibraryId, Title = "Films", MediaType = type, Destination = destination };

    private IRenderedComponent<LibraryDestinationDialog> Render(
        BunitContext ctx, AdminDestinationLibraryDto library, IReadOnlyList<MediaServiceDto> services, int others = 1) =>
        ctx.Render<LibraryDestinationDialog>(p => p
            .AddCascadingValue(_dialog)
            .Add(d => d.Library, library)
            .Add(d => d.Services, services)
            .Add(d => d.OtherDestinations, others));

    private static void Pick(IRenderedComponent<LibraryDestinationDialog> cut, string testId, string option) =>
        cut.FindAll($"[data-testid='{testId}'] .k7-select-option").Single(o => o.TextContent.Trim() == option).Click();

    private static string Shown(IRenderedComponent<LibraryDestinationDialog> cut, string testId) =>
        cut.Find($"[data-testid='{testId}'] .k7-select-text").TextContent.Trim();

    private LibraryDestinationDto? Closed()
    {
        var call = _dialog.ReceivedCalls().Single(c => c.GetMethodInfo().Name == nameof(IK7DialogInstance.Close));
        return ((LibraryDestinationDialogResult)((K7DialogResult)call.GetArguments()[0]!).Data!).Destination;
    }

    [Test]
    public void Save_ShouldCloseWithTheChosenFolderAndProfile_AndTheNameOfTheProfile()
    {
        using var ctx = CreateContext(Listed());
        var cut = Render(ctx, Library(), [Radarr, Radarr4K]);

        cut.Find(Save).HasAttribute("disabled").Should().BeTrue("nothing is chosen yet");
        Pick(cut, "destination-folder", "/media/movies-4k");
        Pick(cut, "destination-profile", "Ultra-HD");
        cut.Find(Save).Click();

        Closed().Should().Be(new LibraryDestinationDto
        {
            LibraryId = LibraryId,
            ServiceId = "radarr",
            RootFolderPath = "/media/movies-4k",
            QualityProfileId = 6,
            QualityProfileName = "Ultra-HD"
        });
        _discovery.Received(1).GetArrConnectionOptionsAsync(
            Arg.Is<ArrConnectionRequest>(r => r.ServiceId == "radarr" && r.ApiKey == ""), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Save_ShouldMakeTheOnlyLinkedLibraryTheDefault()
    {
        using var ctx = CreateContext(Listed() with { RootFolders = ["/media/movies"], QualityProfiles = [new ArrQualityProfileDto { Id = 4, Name = "HD" }] });
        var cut = Render(ctx, Library(), [Radarr], others: 0);

        cut.Find("[data-testid='destination-default'] input").HasAttribute("disabled").Should().BeTrue();
        cut.Find(Save).Click();

        Closed()!.IsDefault.Should().BeTrue();
        Closed()!.RootFolderPath.Should().Be("/media/movies", "a single choice is taken");
    }

    [Test]
    public void Folder_ShouldBeShownAsMissing_AndBlockValidate_WhenTheServiceNoLongerListsIt()
    {
        using var ctx = CreateContext(Listed());
        var cut = Render(ctx, Library(new LibraryDestinationDto
        {
            LibraryId = LibraryId,
            ServiceId = "radarr",
            RootFolderPath = "/gone",
            QualityProfileId = 4,
            QualityProfileName = "HD-1080p"
        }), [Radarr]);

        Shown(cut, "destination-folder").Should().Contain("/gone");
        cut.Find("[data-testid='destination-problem']").TextContent.Should().Contain("GoneChoose");
        cut.Find(Save).HasAttribute("disabled").Should().BeTrue();

        Pick(cut, "destination-folder", "/media/movies");

        cut.Find(Save).HasAttribute("disabled").Should().BeFalse();
    }

    [Test]
    public void Unreachable_ShouldKeepTheSavedValues_LockTheFields_AndStillValidate()
    {
        using var ctx = CreateContext(new ArrConnectionResultDto { Success = false, Error = "timeout" });
        var saved = new LibraryDestinationDto
        {
            LibraryId = LibraryId,
            ServiceId = "radarr",
            RootFolderPath = "/media/movies",
            QualityProfileId = 4,
            QualityProfileName = "HD-1080p",
            IsDefault = true
        };
        var cut = Render(ctx, Library(saved), [Radarr]);

        cut.Find("[data-testid='destination-unreachable']").TextContent.Should().Contain("timeout");
        Shown(cut, "destination-profile").Should().Contain("HD-1080p");
        cut.Find("[data-testid='destination-folder'] button.k7-select").HasAttribute("disabled").Should().BeTrue();
        cut.Find(Save).Click();

        Closed().Should().Be(saved);
    }

    [Test]
    public void Service_ShouldStartWithoutFolderAndProfile_WhenAnotherOneIsChosen()
    {
        using var ctx = CreateContext(Listed());
        var cut = Render(ctx, Library(new LibraryDestinationDto
        {
            LibraryId = LibraryId,
            ServiceId = "radarr",
            RootFolderPath = "/media/movies",
            QualityProfileId = 4
        }), [Radarr, Radarr4K]);

        Pick(cut, "destination-service", "Radarr 4K");

        Shown(cut, "destination-profile").Should().Contain("NotSelected");
        cut.Find(Save).HasAttribute("disabled").Should().BeTrue();
        _discovery.Received(1).GetArrConnectionOptionsAsync(
            Arg.Is<ArrConnectionRequest>(r => r.ServiceId == "radarr-2"), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Sonarr_ShouldSendTheSeriesTypeOfTheLibrary()
    {
        using var ctx = CreateContext(Listed());
        var cut = Render(ctx, Library(type: LibraryMediaType.Serie), [Sonarr]);
        Pick(cut, "destination-folder", "/media/movies");
        Pick(cut, "destination-profile", "HD-1080p");

        Pick(cut, "destination-series-type", "SeriesTypeAnime {0}");
        cut.Find(Save).Click();

        Closed()!.SeriesType.Should().Be(SonarrSeriesTypes.Anime);
    }

    [Test]
    public void Remove_ShouldCloseWithoutDestination_WhenTheLibraryWasLinked()
    {
        using var ctx = CreateContext(Listed());
        var cut = Render(ctx, Library(new LibraryDestinationDto
        {
            LibraryId = LibraryId,
            ServiceId = "radarr",
            RootFolderPath = "/media/movies",
            QualityProfileId = 4
        }), [Radarr]);

        cut.Find("[data-testid='destination-remove']").Click();

        Closed().Should().BeNull();
    }

    [Test]
    public void Remove_ShouldNotShow_WhenTheLibraryIsNotLinked()
    {
        using var ctx = CreateContext(Listed());

        var cut = Render(ctx, Library(), [Radarr]);

        cut.FindAll("[data-testid='destination-remove']").Should().BeEmpty();
    }
}
