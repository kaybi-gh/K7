using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// "More" line of a media menu: report a problem (only when reports are on and the account may),
/// hide the media, and edit the metadata where the menu has no line of its own for it.
/// </summary>
public partial class MediaMoreMenu
{
    private bool _canReport;

    [Inject] private IMediaIssueAccess IssueAccess { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;

    [Parameter, EditorRequired] public Guid MediaId { get; set; }

    [Parameter, EditorRequired] public MediaType? MediaType { get; set; }

    /// <summary>Shown in the title of the report dialog.</summary>
    [Parameter] public string? MediaTitle { get; set; }

    /// <summary>Hides the media. No entry without it.</summary>
    [Parameter] public EventCallback OnHide { get; set; }

    /// <summary>Hiding opens a dialog (an administrator chooses for whom) instead of doing it at once.</summary>
    [Parameter] public bool HideAsks { get; set; }

    /// <summary>Opens the metadata editor. No entry without it.</summary>
    [Parameter] public EventCallback OnEditMetadata { get; set; }

    private bool CanReport =>
        _canReport && MediaType is { } type && MediaIssueCatalog.ReportableTypes.Contains(type);

    protected override async Task OnInitializedAsync() =>
        _canReport = await IssueAccess.CanReportAsync();

    private async Task OpenReportDialogAsync()
    {
        var parameters = new K7DialogParameters<ReportMediaIssueDialog>
        {
            { x => x.MediaId, MediaId },
            { x => x.MediaType, MediaType!.Value }
        };
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        var title = string.IsNullOrWhiteSpace(MediaTitle)
            ? L["DialogTitle"].Value
            : string.Format(L["DialogTitleFor"], MediaTitle);

        await DialogService.ShowAsync<ReportMediaIssueDialog>(title, parameters, options);
    }
}
