using System.Net;
using System.Net.Http;
using K7.Clients.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;

namespace K7.Clients.Shared.UI.Layout;

public class K7ErrorBoundary : ErrorBoundary, IDisposable
{
    [Inject] private IClientErrorReporter ErrorReporter { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    private DateTime _lastErrorTime;
    private int _errorCount;

    private static readonly TimeSpan ErrorWindow = TimeSpan.FromSeconds(5);
    private const int MaxAutoRecovers = 2;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        Navigation.LocationChanged += OnLocationChanged;
    }

    public void Dispose()
    {
        Navigation.LocationChanged -= OnLocationChanged;
        GC.SuppressFinalize(this);
    }

    // The error belongs to the page that threw it: the next page starts clean.
    private void OnLocationChanged(object? sender, LocationChangedEventArgs e) => _ = InvokeAsync(() =>
    {
        if (CurrentException is null)
            return;

        _errorCount = 0;
        Recover();
    });

    protected override Task OnErrorAsync(Exception exception)
    {
        if (exception is OperationCanceledException)
        {
            _ = InvokeAsync(Recover);
            return Task.CompletedTask;
        }

        if (exception is HttpRequestException { StatusCode: HttpStatusCode.Forbidden })
        {
            try
            {
                Navigation.NavigateTo("/", replace: true);
            }
            catch
            {
            }

            _ = InvokeAsync(Recover);
            return Task.CompletedTask;
        }

        try
        {
            ErrorReporter.ReportError(exception, "ErrorBoundary");
        }
        catch
        {
            // Best-effort - don't let reporting failure prevent recovery
        }

        var now = DateTime.UtcNow;

        if (now - _lastErrorTime > ErrorWindow)
        {
            _errorCount = 0;
        }

        _lastErrorTime = now;
        _errorCount++;

        if (_errorCount <= MaxAutoRecovers)
        {
            _ = InvokeAsync(Recover);
        }

        return Task.CompletedTask;
    }
}
