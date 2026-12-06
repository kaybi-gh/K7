using System.Net;
using K7.Shared.Dtos;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Retrospectives;

public enum RetrospectiveViewState
{
    Loading,
    Content,
    NotFound,
    TooManyAttempts,
    Error
}

public partial class RetrospectivePage
{
    private RetrospectiveViewState _state = RetrospectiveViewState.Loading;
    private RetrospectiveDto? _retrospective;

    [Inject] private IPublicShareService PublicShare { get; set; } = default!;
    [Inject] private NavigationManager NavigationManager { get; set; } = default!;

    /// <summary>Only there for the link preview of the server: the token alone opens the link.</summary>
    [Parameter] public Guid? LinkId { get; set; }

    private string StateIcon => _state switch
    {
        RetrospectiveViewState.TooManyAttempts => Phosphor.Prohibit,
        RetrospectiveViewState.Error => Phosphor.WarningCircle,
        _ => Phosphor.LinkBreak
    };

    private string StateTitle => _state switch
    {
        RetrospectiveViewState.TooManyAttempts => L["TooManyAttemptsTitle"],
        RetrospectiveViewState.Error => L["ErrorTitle"],
        _ => L["NotFoundTitle"]
    };

    private string StateText => _state switch
    {
        RetrospectiveViewState.TooManyAttempts => L["TooManyAttemptsText"],
        RetrospectiveViewState.Error => L["ErrorText"],
        _ => L["NotFoundText"]
    };

    protected override async Task OnInitializedAsync()
    {
        var token = Uri.UnescapeDataString(new Uri(NavigationManager.Uri).Fragment.TrimStart('#'));
        if (string.IsNullOrWhiteSpace(token))
        {
            _state = RetrospectiveViewState.NotFound;
            return;
        }

        try
        {
            // One answer for every closed door (unknown, expired, revoked, turned off): the
            // page cannot tell them apart either.
            _retrospective = await PublicShare.OpenRetrospectiveAsync(token);
            _state = _retrospective is null ? RetrospectiveViewState.NotFound : RetrospectiveViewState.Content;
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.TooManyRequests)
        {
            _state = RetrospectiveViewState.TooManyAttempts;
        }
        catch (HttpRequestException)
        {
            _state = RetrospectiveViewState.Error;
        }
    }
}
