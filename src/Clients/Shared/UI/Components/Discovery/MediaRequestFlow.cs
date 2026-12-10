using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Components.Discovery;

/// <summary>
/// How a title is asked for, the same from its page and from the menu of its card: a movie or an
/// album goes in one click unless the account chooses a library or a profile, a series with
/// seasons and an artist open the request dialog. Each answer of the server is said in a
/// snackbar.
/// </summary>
public sealed class MediaRequestFlow(
    IDiscoveryService discovery,
    IK7DialogService dialogs,
    IK7Snackbar snackbar,
    IStringLocalizer<MediaRequestFlow> localizer)
{
    /// <summary>
    /// Asks for <paramref name="title"/>, through the dialog when there is something to choose.
    /// True when the server answered, so what the screen shows may have changed; false when the
    /// dialog was closed or the server could not be reached.
    /// </summary>
    /// <param name="seasons">Seasons of a series ticked when the dialog opens.</param>
    public async Task<bool> RequestAsync(
        ExternalTitleDetailsDto title,
        IReadOnlyList<int>? seasons = null,
        CancellationToken cancellationToken = default)
    {
        if (title.MediaType == MediaType.MusicArtist)
        {
            var artist = await ShowDialogAsync(title, new K7DialogParameters<MediaRequestDialog>
            {
                { x => x.MediaType, MediaType.MusicArtist },
                { x => x.RequestRights, title.RequestRights },
                { x => x.QuotaRemaining, title.QuotaRemaining },
                { x => x.Destinations, title.Destinations },
                { x => x.CanChooseProfile, title.CanChooseProfile }
            });
            return artist is not null
                && await SendAsync(() => discovery.CreateArtistRequestAsync(title.ExternalId, artist.Options, cancellationToken));
        }

        if (title is { MediaType: MediaType.Serie, Seasons.Count: > 0 })
        {
            var serie = await ShowDialogAsync(title, new K7DialogParameters<MediaRequestDialog>
            {
                { x => x.MediaType, MediaType.Serie },
                { x => x.Seasons, title.Seasons },
                { x => x.Follows, title.SerieFollows },
                { x => x.RequestRights, title.RequestRights },
                { x => x.QuotaRemaining, title.QuotaRemaining },
                { x => x.InitialSeasons, seasons ?? [] },
                { x => x.Destinations, title.Destinations },
                { x => x.CanChooseProfile, title.CanChooseProfile }
            });
            if (serie is null)
                return false;

            return serie.FollowOnly
                ? await FollowAsync(title.ExternalId, serie.Options, cancellationToken)
                : await SendAsync(() => discovery.CreateSerieRequestAsync(title.ExternalId, serie.Options, cancellationToken));
        }

        // The dialog opens to choose the library among several, or the profile with the advanced right.
        if (HasChoice(title))
        {
            var choice = await ShowDialogAsync(title, new K7DialogParameters<MediaRequestDialog>
            {
                { x => x.MediaType, title.MediaType },
                { x => x.Destinations, title.Destinations },
                { x => x.CanChooseProfile, title.CanChooseProfile }
            });
            return choice is not null
                && await SendAsync(() => discovery.CreateMediaRequestAsync(title.MediaType, title.ExternalId, choice.Options, cancellationToken));
        }

        return await SendAsync(() => discovery.CreateMediaRequestAsync(title.MediaType, title.ExternalId, cancellationToken));
    }

    /// <summary>Adds the voice of the account to a pending request of someone else ("I want it too").</summary>
    public Task<bool> JoinAsync(Guid requestId, CancellationToken cancellationToken = default) =>
        SendAsync(
            () => discovery.JoinMediaRequestAsync(requestId, cancellationToken),
            localizer["JoinedPending"],
            localizer["JoinedApproved"]);

    /// <summary>What to tell the account when the server refused, from the code it gave.</summary>
    public string RefusalMessage(string? errorCode) => errorCode switch
    {
        MediaRequestErrorCodes.AlreadyInCatalog => localizer["ErrorAlreadyInCatalog"],
        MediaRequestErrorCodes.AlreadyRequested => localizer["ErrorAlreadyRequested"],
        MediaRequestErrorCodes.QuotaExceeded => localizer["ErrorQuotaExceeded"],
        MediaRequestErrorCodes.DestinationNotAvailable => localizer["ErrorDestinationNotAvailable"],
        MediaRequestErrorCodes.ProfileNotAvailable => localizer["ErrorProfileNotAvailable"],
        MediaRequestErrorCodes.NotPending => localizer["ErrorNotPending"],
        _ => localizer["ErrorNotAllowed"]
    };

    // Several libraries open to the account, or the right to choose the profile.
    private static bool HasChoice(ExternalTitleDetailsDto title) =>
        title.Destinations.Count > 0
        && (title.CanChooseProfile || (title.Destinations.Count > 1 && title.Destinations.All(d => d.LockedReason is null)));

    private async Task<MediaRequestChoice?> ShowDialogAsync(ExternalTitleDetailsDto title, K7DialogParameters<MediaRequestDialog> parameters)
    {
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await dialogs.ShowAsync<MediaRequestDialog>(string.Format(localizer["RequestTitle"], title.Title), parameters, options);
        var result = await dialog.Result;
        return result is { Canceled: false, Data: MediaRequestChoice choice } ? choice : null;
    }

    private Task<bool> SendAsync(Func<Task<MediaRequestResult>> send) =>
        SendAsync(send, localizer["RequestSentPending"], localizer["RequestSent"]);

    private async Task<bool> SendAsync(Func<Task<MediaRequestResult>> send, string pendingMessage, string approvedMessage)
    {
        try
        {
            var result = await send();
            if (result.Succeeded)
                snackbar.Add(result.Request!.Status == MediaRequestStatus.Pending ? pendingMessage : approvedMessage, K7Severity.Success);
            else
                snackbar.Add(RefusalMessage(result.ErrorCode), K7Severity.Warning);

            return true;
        }
        catch (HttpRequestException)
        {
            snackbar.Add(localizer["ActionFailed"], K7Severity.Error);
            return false;
        }
    }

    private async Task<bool> FollowAsync(string externalId, MediaRequestOptions options, CancellationToken cancellationToken)
    {
        try
        {
            var result = await discovery.FollowSerieAsync(
                externalId,
                new SerieFollowRequest
                {
                    FollowUpcomingSeasons = options.FollowUpcomingSeasons,
                    FollowWhileWatching = options.FollowWhileWatching
                },
                cancellationToken);
            if (result.Succeeded)
            {
                snackbar.Add(
                    result.Follows!.Any(f => !f.IsActive) ? localizer["FollowStartedPending"] : localizer["FollowStarted"],
                    K7Severity.Success);
            }
            else
            {
                snackbar.Add(
                    result.ErrorCode == MediaRequestErrorCodes.AlreadyRequested ? localizer["FollowExists"] : RefusalMessage(result.ErrorCode),
                    K7Severity.Warning);
            }

            return true;
        }
        catch (HttpRequestException)
        {
            snackbar.Add(localizer["ActionFailed"], K7Severity.Error);
            return false;
        }
    }
}
