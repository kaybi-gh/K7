using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Server.Domain.Enums;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// "Report a problem" entry of a media menu. It opens the dialog that sends the problem to the
/// administrators. Hidden unless problem reports are on and the user holds the capability.
/// </summary>
public partial class ReportIssueMenuSection
{
    [Inject] private IMediaIssueAccess IssueAccess { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;

    [Parameter, EditorRequired] public Guid MediaId { get; set; }

    [Parameter, EditorRequired] public MediaType MediaType { get; set; }

    /// <summary>Shown in the dialog title.</summary>
    [Parameter] public string? MediaTitle { get; set; }

    private bool _canReport;

    protected override async Task OnInitializedAsync() =>
        _canReport = await IssueAccess.CanReportAsync();

    private async Task OpenDialogAsync()
    {
        var parameters = new K7DialogParameters<ReportMediaIssueDialog>
        {
            { x => x.MediaId, MediaId },
            { x => x.MediaType, MediaType }
        };
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        var title = string.IsNullOrWhiteSpace(MediaTitle)
            ? L["DialogTitle"].Value
            : string.Format(L["DialogTitleFor"], MediaTitle);

        await DialogService.ShowAsync<ReportMediaIssueDialog>(title, parameters, options);
    }
}
