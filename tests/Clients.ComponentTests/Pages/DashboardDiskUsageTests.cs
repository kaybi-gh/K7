using K7.Clients.Shared.UI.Pages.Admin.Components;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Pages;

[TestFixture]
public class DashboardDiskUsageTests
{
    private const long Gb = 1024L * 1024 * 1024;

    private IServerInfoService _api = null!;

    [Test]
    public void Bar_ShouldEndWithTheFreeRoom()
    {
        using var ctx = CreateContext(Usage(Disk(freeGb: 15, Library("Films", 60), Library("Anime", 10))));

        var cut = ctx.Render<DashboardDiskUsage>();

        cut.FindAll(".disk-usage__bar > span").Select(part => part.GetAttribute("style")).Should().Equal(
            $"flex-grow: {60 * Gb}", $"flex-grow: {10 * Gb}", $"flex-grow: {15 * Gb}", $"flex-grow: {15 * Gb}");
        cut.Find(".disk-usage__part--free").Should().Be(cut.FindAll(".disk-usage__bar > span")[^1]);
        cut.FindAll(".disk-usage__share--low").Should().ContainSingle();
    }

    [Test]
    public void Row_ShouldOpenTheLibrary()
    {
        var library = Library("Films", 60);
        using var ctx = CreateContext(Usage(Disk(freeGb: 30, library)));

        var cut = ctx.Render<DashboardDiskUsage>();

        cut.Find("a.disk-usage__row").GetAttribute("href").Should().Be($"/admin/libraries/{library.Id}");
        cut.FindAll(".disk-usage__row").Should().HaveCount(2, "the rest of the disk has its own line");
    }

    [Test]
    public void Row_ShouldLightItsPartOfTheBar_WhenFocused()
    {
        using var ctx = CreateContext(Usage(Disk(freeGb: 30, Library("Films", 60), Library("Anime", 5))));
        var cut = ctx.Render<DashboardDiskUsage>();

        cut.FindAll(".disk-usage__item")[1].FocusIn();

        cut.FindAll(".disk-usage__bar > span")[1].ClassList.Should().Contain("disk-usage__part--active");
        cut.FindAll(".disk-usage__part--active").Should().ContainSingle();
    }

    [Test]
    public void K7Files_ShouldUnfold()
    {
        var disk = Disk(freeGb: 30) with { K7Files = [new DiskUsageFilesDto { Kind = DiskUsageFileKind.Pictures, SizeBytes = Gb }] };
        using var ctx = CreateContext(Usage(disk));
        var cut = ctx.Render<DashboardDiskUsage>();
        cut.FindAll(".disk-usage__details").Should().BeEmpty();

        cut.Find("button.disk-usage__row").Click();

        cut.Find(".disk-usage__details dt").TextContent.Should().Be("DiskFilesPictures");
        cut.Find("button.disk-usage__row").GetAttribute("aria-expanded").Should().Be("true");
    }

    [Test]
    public void Title_ShouldNameTheDiskAfterItsLibraries_WhenThereAreSeveralDisks()
    {
        using var ctx = CreateContext(Usage(
            Disk(freeGb: 30) with { Device = "/dev/sda1", HoldsApplication = true },
            Disk(freeGb: 30, Library("Films", 5)) with { Device = "/dev/sdb1" }));

        var cut = ctx.Render<DashboardDiskUsage>();

        cut.FindAll(".disk-usage__title").Select(t => t.TextContent).Should().Equal("DiskSystem", "Films");
        cut.FindAll(".disk-usage__device").Select(t => t.TextContent).Should().Equal("/dev/sda1", "/dev/sdb1");
    }

    [Test]
    public void Tick_ShouldAskAgain_OnlyWhileTheServerCounts()
    {
        var usage = Usage(Disk(freeGb: 30));
        using var ctx = CreateContext(usage with { IsMeasuring = true, MeasuredAt = null });
        var cut = ctx.Render<DashboardDiskUsage>();
        _api.GetDiskUsageAsync(default).ReturnsForAnyArgs(usage);

        cut.Render(p => p.Add(c => c.Tick, DateTime.UtcNow));
        cut.Render(p => p.Add(c => c.Tick, DateTime.UtcNow.AddSeconds(5)));

        _api.ReceivedWithAnyArgs(2).GetDiskUsageAsync(default);
    }

    [Test]
    public void Dashboard_ShouldSaySo_WhenTheServerDoesNotKnowTheUsage()
    {
        using var ctx = CreateContext(null);

        ctx.Render<DashboardDiskUsage>().Find(".disk-usage__empty").TextContent.Should().Be("NoDiskVolumesYet");
    }

    [Test]
    public void Health_ShouldDrawThePartOfK7InTheMachine()
    {
        using var ctx = CreateContext(null);
        var snapshot = Snapshot(DateTime.UtcNow) with { MachineCpuPercent = 60, MachineMemoryUsedMb = 600, MachineMemoryTotalMb = 1000 };

        var cut = ctx.Render<ServerHealthCharts>(p => p.Add(c => c.Snapshots, [snapshot, snapshot with { Timestamp = snapshot.Timestamp.AddSeconds(5) }]));

        cut.FindAll(".k7-area-chart__line--part").Should().HaveCount(2, "the bandwidth has no part");
        cut.FindAll(".dashboard-health__dot").Should().HaveCount(2);
    }

    [Test]
    public void Health_ShouldShowK7Alone_WhenTheServerDoesNotKnowTheMachine()
    {
        using var ctx = CreateContext(null);

        var cut = ctx.Render<ServerHealthCharts>(p => p.Add(c => c.Snapshots, [Snapshot(DateTime.UtcNow)]));

        cut.FindAll(".k7-area-chart__line--part").Should().BeEmpty();
        cut.FindAll(".dashboard-health__detail").Select(d => d.TextContent.Trim()).Should().StartWith(["K7Only", "K7Only"]);
    }

    private static ServerMetricsSnapshotDto Snapshot(DateTime at) => new()
    {
        Timestamp = at,
        CpuPercent = 12,
        MemoryUsedMb = 200,
        MemoryTotalMb = 1000,
        NetworkMbps = 3
    };

    private static DiskUsageDto Usage(params DiskUsageDiskDto[] disks) => new() { Disks = disks, MeasuredAt = DateTime.UtcNow };

    private static DiskUsageDiskDto Disk(long freeGb, params DiskUsageLibraryDto[] libraries) => new()
    {
        Device = "/dev/sda1",
        TotalBytes = 100 * Gb,
        FreeBytes = freeGb * Gb,
        Libraries = libraries
    };

    private static DiskUsageLibraryDto Library(string title, long sizeGb) => new()
    {
        Id = Guid.NewGuid(),
        Title = title,
        MediaType = LibraryMediaType.Movie,
        FileCount = 3,
        SizeBytes = sizeGb * Gb
    };

    private BunitContext CreateContext(DiskUsageDto? usage)
    {
        var ctx = new BunitContext();
        _api = Substitute.For<IServerInfoService>();
        _api.GetDiskUsageAsync(default).ReturnsForAnyArgs(usage);
        ctx.Services.AddSingleton(_api);

        var localizer = Substitute.For<IStringLocalizer<AdminDashboardPanel>>();
        localizer[Arg.Any<string>()].Returns(call => new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(localizer);
        return ctx;
    }
}
