using AwesomeAssertions;
using Bunit;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Shared.Dtos;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NUnit.Framework;

namespace K7.Clients.ComponentTests.Pages;

[TestFixture]
public class AdminTranscodingPanelTests
{
    private readonly ITranscodeAdminService _transcode = Substitute.For<ITranscodeAdminService>();

    [Test]
    public async Task Bar_ShouldSaveAndGoQuiet_WhenASettingChanged()
    {
        using var ctx = CreateContext();
        var cut = ctx.Render<AdminTranscodingPanel>();
        Bar(cut).IsDirty.Should().BeFalse();

        await cut.InvokeAsync(() => cut.FindComponent<K7TextField<int>>().Instance.ValueChanged.InvokeAsync(4));
        Bar(cut).IsDirty.Should().BeTrue();
        await cut.InvokeAsync(() => Bar(cut).OnSave.InvokeAsync());

        await _transcode.Received(1).UpdateSettingsAsync(Arg.Is<TranscodeSettingsDto>(s => s.MaxConcurrentTranscodes == 4), Arg.Any<CancellationToken>());
        Bar(cut).IsDirty.Should().BeFalse();
    }

    [Test]
    public async Task Bar_ShouldPutBackWhatWasSaved_WhenCanceled()
    {
        using var ctx = CreateContext();
        var cut = ctx.Render<AdminTranscodingPanel>();

        await cut.InvokeAsync(() => cut.FindComponent<K7TextField<int>>().Instance.ValueChanged.InvokeAsync(4));
        await cut.InvokeAsync(() => Bar(cut).OnCancel.InvokeAsync());

        cut.FindComponent<K7TextField<int>>().Instance.Value.Should().Be(2);
        Bar(cut).IsDirty.Should().BeFalse();
    }

    private static K7SettingsActionBar Bar(IRenderedComponent<AdminTranscodingPanel> cut) =>
        cut.FindComponent<K7SettingsActionBar>().Instance;

    private BunitContext CreateContext()
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        _transcode.ClearReceivedCalls();
        _transcode.GetSettingsAsync(Arg.Any<CancellationToken>()).Returns(new TranscodeSettingsDto { MaxConcurrentTranscodes = 2 });
        ctx.Services.AddLogging();
        ctx.Services.AddLocalization(options => options.ResourcesPath = "Resources");
        ctx.Services.AddSingleton(_transcode);
        ctx.Services.AddSingleton(Substitute.For<IDeviceStorageService>());
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        ctx.Services.AddSingleton(Substitute.For<IK7Snackbar>());
        ctx.Services.AddSingleton(Substitute.For<IK7DialogService>());
        return ctx;
    }
}
