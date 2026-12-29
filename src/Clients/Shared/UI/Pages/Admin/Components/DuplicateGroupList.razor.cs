using K7.Clients.Shared.Interfaces;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Diagnostics;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Components;

/// <summary>The duplicates, each one with its copies, so that the button says which copy stays.</summary>
public partial class DuplicateGroupList
{
    [Parameter, EditorRequired] public IReadOnlyList<DuplicateGroupDto> Groups { get; set; } = [];
    [Parameter] public bool Disabled { get; set; }
    [Parameter] public EventCallback<(DuplicateGroupDto Group, DuplicateEntryDto Entry)> OnKeep { get; set; }
    [Parameter] public EventCallback<(DuplicateGroupDto Group, DuplicateEntryDto Entry)> OnReIdentify { get; set; }
    [Parameter] public EventCallback<DuplicateGroupDto> OnIgnore { get; set; }

    [Inject] private IK7ServerService ApiClient { get; set; } = default!;

    internal static string GroupId(DuplicateGroupDto group) => $"duplicate-group-{group.Entries[0].Id:N}";

    private string? GetPictureUrl(DuplicateEntryDto entry) =>
        ApiClient.GetAbsoluteUri(entry.Picture?.GetUri(MetadataPictureSize.Small)?.OriginalString)?.AbsoluteUri;
}
