using K7.Server.Domain.Enums;

namespace K7.Clients.Shared.UI.Pages;

public partial class NotFound
{
    private bool _signedIn;

    protected override async Task OnInitializedAsync()
    {
        // Signed in, the welcome page would lead straight back here, again and again.
        var state = await AuthStateProvider.GetAuthenticationStateAsync();
        if (state.User.Identity?.IsAuthenticated == true)
        {
            _signedIn = true;
            return;
        }

        var isWeb = DeviceService.GetClientType() == ClientType.Web;
        var returnUrl = Uri.EscapeDataString(Navigation.Uri);

        if (!isWeb && LocalUserService.GetAll().Count > 0)
        {
            Navigation.NavigateTo($"/select-profile?returnUrl={returnUrl}", replace: true);
            return;
        }

        if (isWeb)
        {
            Navigation.NavigateTo($"/welcome?returnUrl={returnUrl}", forceLoad: true, replace: true);
            return;
        }

        Navigation.NavigateTo($"/welcome?returnUrl={returnUrl}", replace: true);
    }
}
