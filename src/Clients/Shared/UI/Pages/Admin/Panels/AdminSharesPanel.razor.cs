using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

public partial class AdminSharesPanel
{
    public const string BasePath = "/admin/shares";

    /// <summary>The address of the list filtered on the shares of one account.</summary>
    public static string UserHref(Guid userId) => $"{BasePath}?userId={userId}";

    /// <summary>Share whose sheet is open. Null shows the list.</summary>
    [Parameter] public Guid? ShareId { get; set; }
}
