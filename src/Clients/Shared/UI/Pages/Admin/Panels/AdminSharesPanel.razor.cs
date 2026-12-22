using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

public partial class AdminSharesPanel
{
    public const string BasePath = "/admin/shares";

    /// <summary>Share whose sheet is open. Null shows the list.</summary>
    [Parameter] public Guid? ShareId { get; set; }
}
