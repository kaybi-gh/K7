using System.Globalization;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Shared.Dtos;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Components.Retrospectives;

public partial class RetrospectiveShareDialog
{
    private const int DefaultExpiryDays = 30;

    private bool _isCreating;
    private int _expiryDays = DefaultExpiryDays;
    private string? _shownLink;
    private IReadOnlyList<RetrospectiveLinkDto> _links = [];

    [Inject] private IRetrospectiveService RetrospectiveService { get; set; } = default!;
    [Inject] private IK7ServerService ServerService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = default!;

    /// <summary>Calendar year a new link shows.</summary>
    [Parameter] public int Year { get; set; }

    /// <summary>Time zone the retrospective of a new link is read in.</summary>
    [Parameter] public string TimeZoneId { get; set; } = "UTC";

    /// <summary>Off when the administrator closed public links: only the profile hint shows.</summary>
    [Parameter] public bool PublicLinksEnabled { get; set; }

    private IReadOnlyList<ButtonGroupOption<int>> ExpiryOptions =>
    [
        new(7, L["Expiry7"]),
        new(30, L["Expiry30"]),
        new(90, L["Expiry90"]),
        new(0, L["ExpiryNever"])
    ];

    protected override async Task OnInitializedAsync()
    {
        if (PublicLinksEnabled)
            await LoadLinksAsync();
    }

    private void Close() => Dialog.Cancel();

    private async Task LoadLinksAsync()
    {
        try
        {
            _links = await RetrospectiveService.GetRetrospectiveLinksAsync();
        }
        catch (HttpRequestException)
        {
            _links = [];
        }
    }

    private async Task CreateLinkAsync()
    {
        if (_isCreating)
            return;

        _isCreating = true;
        try
        {
            var created = await RetrospectiveService.CreateRetrospectiveLinkAsync(new CreateRetrospectiveLinkRequest
            {
                From = new DateOnly(Year, 1, 1),
                To = new DateOnly(Year, 12, 31),
                TimeZoneId = TimeZoneId,
                ExpiresAt = _expiryDays > 0 ? DateTimeOffset.UtcNow.AddDays(_expiryDays) : null
            });

            _shownLink = RetrospectiveLinks.Build(ServerService, created.Id, created.Token);
            await LoadLinksAsync();
        }
        catch (HttpRequestException)
        {
            Snackbar.Add(L["ErrorCreate"], K7Severity.Error);
        }
        finally
        {
            _isCreating = false;
        }
    }

    private async Task OnRenewedAsync(RetrospectiveLinkCreatedDto renewed)
    {
        _shownLink = RetrospectiveLinks.Build(ServerService, renewed.Id, renewed.Token);
        Snackbar.Add(L["Renewed"], K7Severity.Success);
        await LoadLinksAsync();
    }

    private async Task CopyLinkAsync()
    {
        if (_shownLink is null)
            return;

        await JS.InvokeVoidAsync("K7.shareOrCopy", _shownLink);
        Snackbar.Add(L["Copied"], K7Severity.Success);
    }

    private static string FormatYear(int year) => year.ToString(CultureInfo.InvariantCulture);
}
