using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Pages.Admin.Dialogs;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Clients.ComponentTests.Pages;

[TestFixture]
public class BackgroundTaskDialogsTests
{
    private IK7DialogInstance _dialog = null!;
    private K7DialogResult? _result;

    [SetUp]
    public void SetUp()
    {
        _result = null;
        _dialog = Substitute.For<IK7DialogInstance>();
        _dialog.When(d => d.Close(Arg.Any<K7DialogResult>())).Do(call => _result = call.Arg<K7DialogResult>());
    }

    [Test]
    public void Settings_ShouldShowEveryLaneOnce()
    {
        using var ctx = CreateContext(Data());

        var cut = RenderSettings(ctx);

        // One more for the number of tasks at once.
        cut.FindComponents<K7NumberStepper>().Should().HaveCount(Enum.GetValues<BackgroundTaskLane>().Length + 1);
    }

    [Test]
    public void Settings_ShouldKeepTheWorkerCount_WhenPaused()
    {
        using var ctx = CreateContext(Data(workerCount: 6));
        var cut = RenderSettings(ctx);

        cut.Find("input[type=checkbox]").Change(false);
        cut.Find(".k7-dialog-actions .k7-btn--filled").Click();

        var request = _result!.Data.Should().BeOfType<UpdateBackgroundTaskSettingsRequest>().Subject;
        request.IsPaused.Should().BeTrue();
        request.WorkerCount.Should().Be(6);
        request.LaneLimits.Should().ContainKey(BackgroundTaskLane.Metadata).WhoseValue.Should().Be(2);
    }

    [Test]
    public void Settings_ShouldLockTheLimits_WhenPaused()
    {
        using var ctx = CreateContext(Data(isPaused: true));

        var cut = RenderSettings(ctx);

        cut.FindComponents<K7NumberStepper>().Should().OnlyContain(s => s.Instance.Disabled);
        cut.Markup.Should().Contain("RunningPaused");
    }

    [Test]
    public void Settings_ShouldReplaceTheDescription_WhenALaneIsBusy()
    {
        using var ctx = CreateContext(Data(pending: 35));

        var cut = RenderSettings(ctx);

        cut.Markup.Should().Contain("LaneActivity").And.NotContain("LaneHint_Metadata");
        cut.Markup.Should().Contain("LaneHint_Probe");
    }

    [Test]
    public void Help_ShouldTellWhichProviderIsPaused()
    {
        using var ctx = CreateContext(Data());

        var cut = ctx.Render<BackgroundTasksHelpDialog>(p => p.AddCascadingValue(_dialog));

        cut.FindAll(".background-tasks-help__providers li").Should().HaveCount(2);
        cut.Find(".background-tasks-help__provider-paused").TextContent.Should().Contain("ProviderPaused");
        cut.Markup.Should().Contain("ProviderIdle");
    }

    private IRenderedComponent<BackgroundTaskSettingsDialog> RenderSettings(BunitContext ctx) =>
        ctx.Render<BackgroundTaskSettingsDialog>(p => p.AddCascadingValue(_dialog));

    private static BackgroundTaskSettingsDto Data(int workerCount = 3, bool isPaused = false, int pending = 0) => new()
    {
        WorkerCount = workerCount,
        IsPaused = isPaused,
        Lanes = Enum.GetValues<BackgroundTaskLane>()
            .Select(lane => new LaneLimitDto
            {
                Lane = lane,
                Limit = 2,
                ActiveCount = 0,
                PendingCount = lane == BackgroundTaskLane.Metadata ? pending : 0
            })
            .ToList(),
        MetadataProviders =
        [
            new MetadataProviderStatsDto { Provider = "tmdb", Limit = 2, ActiveCount = 0, PendingCount = 0 },
            new MetadataProviderStatsDto { Provider = "tvdb", Limit = 2, ActiveCount = 0, PendingCount = 4, CooldownUntil = DateTimeOffset.UtcNow.AddMinutes(5) }
        ]
    };

    private static BunitContext CreateContext(BackgroundTaskSettingsDto data)
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        var service = Substitute.For<IBackgroundTaskService>();
        service.GetSettingsAsync(Arg.Any<CancellationToken>()).Returns(data);
        ctx.Services.AddSingleton(service);
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        ctx.Services.AddSingleton(new K7HubClient(NullLogger<K7HubClient>.Instance));
        AdminUserRequestsDialogTests.AddLocalizer<BackgroundTaskSettingsDialog>(ctx);
        AdminUserRequestsDialogTests.AddLocalizer<BackgroundTasksHelpDialog>(ctx);
        AdminUserRequestsDialogTests.AddLocalizer<AdminBackgroundTasksPanel>(ctx);
        AdminUserRequestsDialogTests.AddLocalizer<SharedResource>(ctx);
        return ctx;
    }
}
