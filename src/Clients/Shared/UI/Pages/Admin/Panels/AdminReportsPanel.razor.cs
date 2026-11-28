using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services.Diagnostics;
using K7.Shared.Dtos.Diagnostics;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

public partial class AdminReportsPanel
{
    [Inject] private IDiagnosticsService Diagnostics { get; set; } = default!;
    [Inject] private IDiagnosticReportSaver Saver { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    private readonly List<ClientDiagnosticReportListItemDto> _reports = [];
    private bool _loading = true;
    private bool _busy;

    protected override async Task OnInitializedAsync() => await LoadAsync();

    private async Task LoadAsync()
    {
        _loading = true;
        try
        {
            _reports.Clear();
            _reports.AddRange(await Diagnostics.ListDiagnosticReportsAsync());
        }
        catch
        {
            Snackbar.Add(L["LoadFailed"], K7Severity.Error);
        }
        finally
        {
            _loading = false;
        }
    }

    private async Task DownloadAsync(ClientDiagnosticReportListItemDto report)
    {
        if (_busy)
            return;

        _busy = true;
        try
        {
            var bytes = await Diagnostics.DownloadDiagnosticReportAsync(report.Id);
            await Saver.SaveAsync(bytes, "k7-report-" + report.Id.ToString("N") + ".zip");
        }
        catch
        {
            Snackbar.Add(L["DownloadFailed"], K7Severity.Error);
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task DownloadServerAsync()
    {
        if (_busy)
            return;

        _busy = true;
        try
        {
            var bytes = await Diagnostics.DownloadServerDiagnosticReportAsync();
            await Saver.SaveAsync(bytes, "k7-server-report.zip");
        }
        catch
        {
            Snackbar.Add(L["DownloadFailed"], K7Severity.Error);
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task DeleteAsync(ClientDiagnosticReportListItemDto report)
    {
        if (_busy)
            return;

        _busy = true;
        try
        {
            await Diagnostics.DeleteDiagnosticReportAsync(report.Id);
            _reports.Remove(report);
        }
        catch
        {
            Snackbar.Add(L["DeleteFailed"], K7Severity.Error);
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task DeleteAllAsync()
    {
        if (_busy)
            return;

        _busy = true;
        try
        {
            foreach (var report in _reports.ToList())
                await Diagnostics.DeleteDiagnosticReportAsync(report.Id);

            _reports.Clear();
        }
        catch
        {
            Snackbar.Add(L["DeleteFailed"], K7Severity.Error);
            await LoadAsync();
        }
        finally
        {
            _busy = false;
        }
    }

    private static string FormatSize(long bytes)
    {
        if (bytes >= 1024 * 1024)
            return (bytes / (1024d * 1024d)).ToString("0.0") + " MB";

        if (bytes >= 1024)
            return (bytes / 1024d).ToString("0") + " KB";

        return bytes + " B";
    }
}
