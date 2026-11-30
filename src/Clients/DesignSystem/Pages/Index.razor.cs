using K7.Clients.DesignSystem;

namespace K7.Clients.DesignSystem.Pages;

public partial class Index
{
    private IReadOnlyList<string> UncataloguedComponents { get; set; } = [];

    protected override void OnInitialized()
    {
        UncataloguedComponents = DesignCatalog.MissingComponents();
    }
}
