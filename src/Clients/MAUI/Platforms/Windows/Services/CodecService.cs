using System.Runtime.InteropServices;
using K7.Clients.MAUI.Interfaces;
using K7.Clients.Shared.Helpers;
using SharpDX.DXGI;
using WinRT.Interop;

namespace K7.Clients.MAUI.Platforms.Windows.Services;

/// <summary>
/// Reports LibVLC Direct Play capabilities (D3D11VA when the GPU has the decoder).
/// Not WebView2 MSE and not Media Foundation HLS.
/// </summary>
public class CodecService : ICodecService
{
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);

    public async Task<bool> GetHdrSupportAsync()
    {
        try
        {
            if (MainThread.IsMainThread)
                return ReadHdrSupport();

            return await MainThread.InvokeOnMainThreadAsync(ReadHdrSupport);
        }
        catch
        {
            return false;
        }
    }

    private static bool ReadHdrSupport()
    {
        // WinUI 3 has no CoreWindow. DisplayInformation.GetForCurrentView throws 0x80070490 there.
        try
        {
            var native = Microsoft.Maui.Controls.Application.Current?.Windows.FirstOrDefault()?.Handler?.PlatformView as Microsoft.UI.Xaml.Window;
            if (native is null)
                return false;

            var hwnd = WindowNative.GetWindowHandle(native);
            if (hwnd == 0 || !GetWindowRect(hwnd, out var rect))
                return false;

            var x = rect.Left + ((rect.Right - rect.Left) / 2);
            var y = rect.Top + ((rect.Bottom - rect.Top) / 2);
            return MonitorAt(x, y);
        }
        catch
        {
            return false;
        }
    }

    private static bool MonitorAt(int x, int y)
    {
        using var factory = new Factory1();
        for (var adapterIndex = 0; adapterIndex < factory.GetAdapterCount1(); adapterIndex++)
        {
            using var adapter = factory.GetAdapter1(adapterIndex);
            for (var outputIndex = 0; outputIndex < adapter.GetOutputCount(); outputIndex++)
            {
                using var output = adapter.GetOutput(outputIndex);
                using var output6 = output.QueryInterface<Output6>();
                var desc = output6.Description1;
                var bounds = desc.DesktopCoordinates;
                if (x < bounds.Left || x >= bounds.Right || y < bounds.Top || y >= bounds.Bottom)
                    continue;

                return desc.ColorSpace is ColorSpaceType.RgbFullG2084NoneP2020
                    or ColorSpaceType.RgbFullG10NoneP709;
            }
        }

        return false;
    }

    public Task<string[]> GetSupportedVideoCodecsAsync() =>
        Task.FromResult(LibVlcWindowsCapabilities.VideoCodecs);

    public Task<string[]> GetSupportedAudioCodecsAsync() =>
        Task.FromResult(LibVlcWindowsCapabilities.AudioCodecs);

    public Task<string[]> GetSupportedContainersAsync() =>
        Task.FromResult(LibVlcWindowsCapabilities.GetContainers());

    public Task<string[]> GetSupportedVideoProfilesAsync() =>
        Task.FromResult(Array.Empty<string>());

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}
