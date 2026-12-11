using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.MySpace;

/// <summary>
/// Leads the former address of "My requests" (<c>/my-space/requests</c>, with a line and a
/// query) to <see cref="MySpaceRequestsPage.BasePath"/>, in place of the old one in the history.
/// </summary>
public partial class MySpaceRequestsRedirect
{
    public const string FormerPath = "/my-space/requests";

    [Inject] private NavigationManager Navigation { get; set; } = default!;

    /// <summary>The line whose sheet the link opened, if any.</summary>
    [Parameter] public string? ItemKey { get; set; }

    protected override void OnParametersSet() =>
        Navigation.NavigateTo(Target(ItemKey, new Uri(Navigation.Uri).Query), replace: true);

    /// <summary>The address of the page now, with the same line and the same query.</summary>
    public static string Target(string? itemKey, string? query)
    {
        var path = string.IsNullOrEmpty(itemKey)
            ? MySpaceRequestsPage.BasePath
            : $"{MySpaceRequestsPage.BasePath}/{Uri.EscapeDataString(itemKey)}";
        return string.IsNullOrEmpty(query) || query == "?" ? path : path + (query.StartsWith('?') ? query : "?" + query);
    }
}
