using System.Globalization;
using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Discovery;

/// <summary>The rows of a reported problem: what it is, the track, the comment, the dates and the answer.</summary>
public partial class MediaIssueDetails
{
    [Parameter, EditorRequired] public MediaIssueDto Issue { get; set; } = default!;

    /// <summary>Shows who reported the problem: the queue of the administrators needs it, the page of the reporter does not.</summary>
    [Parameter] public bool ShowReporter { get; set; }

    /// <summary>The playback report sent along, as the caller links it. Nothing shows when null.</summary>
    [Parameter] public RenderFragment? ReportContent { get; set; }

    private MediaIssueLabels Labels => new(LabelsLocalizer);

    private string ClosedLabel
    {
        get
        {
            var when = Issue.ResolvedAt is { } at ? FormatDate(at) : "";
            return string.IsNullOrWhiteSpace(Issue.ResolvedByName)
                ? when
                : string.Format(L["ClosedBy"], when, Issue.ResolvedByName);
        }
    }

    private static string FormatDate(DateTimeOffset value) =>
        value.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
}
