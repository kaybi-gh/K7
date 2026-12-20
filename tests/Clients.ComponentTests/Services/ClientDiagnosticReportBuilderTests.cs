using System.Text.Json;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services.Diagnostics;
using K7.Shared;
using K7.Shared.Dtos.Devices;
using K7.Shared.Interfaces;
using Microsoft.JSInterop;

namespace K7.Clients.ComponentTests.Services;

[TestFixture]
public class ClientDiagnosticReportBuilderTests
{
    [Test]
    public async Task Build_ShouldReportTheDefaultsInUse_WhenNoSettingIsStored()
    {
        var playback = await BuildPlaybackConfigAsync(new FakeDeviceStorage());

        playback.GetProperty("audioPassthrough").GetBoolean().Should().BeTrue();
        playback.GetProperty("adaptiveCrossfade").GetBoolean().Should().BeTrue();
        playback.GetProperty("loudness").GetBoolean().Should().BeTrue();
        playback.GetProperty("autoplay").GetBoolean().Should().BeTrue();
        playback.GetProperty("playbackRate").GetDouble().Should().Be(1);
        playback.GetProperty("crossfadeSeconds").GetDouble().Should().Be(6);
        playback.GetProperty("loudnessTargetLufs").GetDouble().Should().Be(-14);
        playback.GetProperty("skipBackSeconds").GetInt32().Should().Be(5);
        playback.GetProperty("videoSkipForwardSeconds").GetInt32().Should().Be(10);
    }

    [Test]
    public async Task Build_ShouldReportTheStoredValue_WhenPassthroughIsTurnedOff()
    {
        var storage = new FakeDeviceStorage();
        storage.Set(PreferenceKeys.VIDEO_AUDIO_PASSTHROUGH, false);

        var playback = await BuildPlaybackConfigAsync(storage);

        playback.GetProperty("audioPassthrough").GetBoolean().Should().BeFalse();
    }

    private static async Task<JsonElement> BuildPlaybackConfigAsync(IDeviceStorageService storage)
    {
        var device = Substitute.For<IDeviceService>();
        device.GetDeviceCodecSummaryAsync().Returns(new DeviceCodecSummaryDto { Containers = [], AudioCodecs = [], VideoCodecs = [] });
        var builder = new ClientDiagnosticReportBuilder(
            device,
            storage,
            Substitute.For<IJSRuntime>(),
            Substitute.For<IDiagnosticsService>(),
            Substitute.For<IClientDiagnosticLog>(),
            Substitute.For<IDiagnosticExtraLogs>(),
            Substitute.For<IPlayerService>(),
            Substitute.For<IAudioPlayerService>(),
            Substitute.For<IServerInfoService>());

        var report = await builder.BuildAsync(includePlayback: false, redactionKey: null, serverVersion: "1.0.0");

        using var config = JsonDocument.Parse(report.ConfigJson!);
        return config.RootElement.GetProperty("playback").Clone();
    }

    private sealed class FakeDeviceStorage : IDeviceStorageService
    {
        private readonly Dictionary<string, object?> _values = [];

        public T? Get<T>(PreferenceKey<T> key, T? defaultValue = default) =>
            _values.TryGetValue(key.Name, out var value) ? (T?)value : defaultValue;

        public void Set<T>(PreferenceKey<T> key, T value) => _values[key.Name] = value;

        public void Remove<T>(PreferenceKey<T> key) => _values.Remove(key.Name);

        public void ClearAllPreferences() => _values.Clear();
    }
}
