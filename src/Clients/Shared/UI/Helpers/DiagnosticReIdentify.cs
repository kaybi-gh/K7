using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Server.Domain.Enums;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>Opens the search of the right title for an entry, from the diagnostics pages.</summary>
internal static class DiagnosticReIdentify
{
    /// <returns>True once a title was chosen.</returns>
    public static async Task<bool> OpenAsync(
        IK7DialogService dialogs,
        IStringLocalizer<AdminDiagnosticsPanel> localizer,
        Guid id,
        MediaType? type,
        Guid? libraryId,
        string name,
        int? year = null,
        string? artist = null)
    {
        var parameters = new K7DialogParameters<ReIdentifyDialog>
        {
            { x => x.MediaId, id },
            { x => x.MediaType, type },
            { x => x.LibraryId, libraryId },
            { x => x.InitialSearchYear, year }
        };
        if (type == MediaType.MusicAlbum)
        {
            parameters.Add(x => x.InitialSearchArtist, artist);
            parameters.Add(x => x.InitialSearchAlbum, name);
        }
        else
        {
            parameters.Add(x => x.InitialSearchQuery, name);
        }

        var dialog = await dialogs.ShowAsync<ReIdentifyDialog>(
            localizer["ReIdentifyTitle"],
            parameters,
            new K7DialogOptions { CloseOnEscapeKey = true, MaxWidth = K7DialogMaxWidth.Medium, FullWidth = true });
        return await dialog.Result is { Canceled: false };
    }
}
