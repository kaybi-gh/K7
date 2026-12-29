using K7.Clients.Shared.Interfaces;
using K7.Server.Domain.Enums;
using K7.Shared.Diagnostics;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Dialogs;

/// <summary>What each issue means and what to do, under the icons, colors and groups of the page.</summary>
public partial class DiagnosticsHelpDialog
{
    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = default!;

    private void Close() => Dialog.Cancel();

    private static IEnumerable<DiagnosticIssue> ListIssues(bool needsYou) =>
        DiagnosticIssueTaxonomy.SurfacedIssues
            .Where(issue => DiagnosticIssueTaxonomy.NeedsAdministrator(issue) == needsYou)
            .OrderByDescending(DiagnosticIssueTaxonomy.GetSeverity)
            .ThenByDescending(issue => issue == DiagnosticIssue.InaccessiblePath);
}
