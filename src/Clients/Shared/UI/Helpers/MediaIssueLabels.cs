using System.Text;
using K7.Server.Domain.Enums;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>
/// Texts of the problem reports: categories, problems and states. A category or a problem
/// is a stable code (see <c>MediaIssueCatalog</c>); its text lives in
/// <c>Resources/Helpers/MediaIssueLabels.resx</c>, under a key built from the code.
/// </summary>
public sealed class MediaIssueLabels(IStringLocalizer<MediaIssueLabels> localizer)
{
    public string Category(string? code) => Read("Category", code);

    public string Problem(string? code) => Read("Problem", code);

    public string Status(MediaIssueStatus status) => localizer["Status" + status];

    /// <summary>The track entry for a reporter who does not know which track it is.</summary>
    public string TrackUnknown => localizer["TrackUnknown"];

    /// <summary>"video.wrong-media" becomes "VideoWrongMedia".</summary>
    public static string KeyOf(string code)
    {
        var key = new StringBuilder(code.Length);
        var upper = true;
        foreach (var c in code)
        {
            if (c is '.' or '-' or '_')
            {
                upper = true;
                continue;
            }

            key.Append(upper ? char.ToUpperInvariant(c) : c);
            upper = false;
        }

        return key.ToString();
    }

    private string Read(string prefix, string? code)
    {
        if (string.IsNullOrEmpty(code))
            return string.Empty;

        var text = localizer[prefix + KeyOf(code)];
        // A code a newer server knows reads as itself rather than as a key.
        return text.ResourceNotFound ? code : text.Value;
    }
}
