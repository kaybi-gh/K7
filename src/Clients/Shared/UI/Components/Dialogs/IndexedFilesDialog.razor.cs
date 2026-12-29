using System.Globalization;
using K7.Clients.Shared.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Dtos.Entities.Metadatas.Files;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

namespace K7.Clients.Shared.UI.Components.Dialogs;

public partial class IndexedFilesDialog
{
    [CascadingParameter] IK7DialogInstance Dialog { get; set; } = default!;

    [Parameter]
    public required MediaDto Media { get; set; }

    [Parameter]
    public EventCallback<Guid> OnReIdentifyFile { get; set; }

    [Inject] private IFederationService FederationService { get; set; } = default!;
    [Inject] private ILogger<IndexedFilesDialog> Logger { get; set; } = default!;

    /// <summary>Beyond, the names no longer fit side by side: a list to pick from.</summary>
    private const int MaxTabs = 3;

    private Guid? _shownId;
    private Dictionary<Guid, IndexedFileDto?> _remoteFileDetails = [];
    private HashSet<Guid> _loadingFiles = [];

    protected override async Task OnInitializedAsync()
    {
        if (Media.RemoteIndexedFiles is { Count: > 0 })
        {
            foreach (var file in Media.RemoteIndexedFiles)
            {
                LoadRemoteFileDetailsAsync(file.Id).FireAndForget(Logger);
            }
        }
    }

    private async Task LoadRemoteFileDetailsAsync(Guid remoteFileId)
    {
        _loadingFiles.Add(remoteFileId);
        StateHasChanged();

        try
        {
            var details = await FederationService.GetRemoteFileDetailsAsync(remoteFileId);
            _remoteFileDetails[remoteFileId] = details;
        }
        catch
        {
            _remoteFileDetails[remoteFileId] = null;
        }
        finally
        {
            _loadingFiles.Remove(remoteFileId);
            StateHasChanged();
        }
    }

    private IEnumerable<FileSheet> GetFiles()
    {
        foreach (var file in Media.IndexedFiles ?? [])
        {
            var video = file.FileMetadata as VideoFileMetadataDto;
            yield return new FileSheet(
                file.Id,
                GetTitle(video?.VideoResolution, video, file.Name),
                GetFacts(file.Size, file.Extension, video?.Duration, video?.VideoBitrate),
                file.Path,
                IsRemote: false,
                file.Size,
                video);
        }

        foreach (var file in Media.RemoteIndexedFiles ?? [])
        {
            var video = _remoteFileDetails.GetValueOrDefault(file.Id)?.FileMetadata as VideoFileMetadataDto;
            yield return new FileSheet(
                file.Id,
                GetTitle(video?.VideoResolution ?? file.VideoResolution, video, file.Name),
                GetFacts(file.Size, file.Extension, video?.Duration ?? file.Duration, video?.VideoBitrate ?? file.VideoBitrate),
                string.Format(L["FederatedFromPeer"], file.PeerServerName ?? L["UnknownPeer"]),
                IsRemote: true,
                file.Size,
                video);
        }
    }

    private Guid ShownId(List<FileSheet> files) =>
        files.Any(f => f.Id == _shownId) ? _shownId!.Value : files.FirstOrDefault()?.Id ?? Guid.Empty;

    private static IReadOnlyList<TabOption<Guid>> GetTabs(List<FileSheet> files) =>
        [.. files.Select(f => new TabOption<Guid>(f.Id, GetChoiceLabel(files, f.Id)))];

    /// <summary>The quality, with the size too when two versions have the same one.</summary>
    private static string GetChoiceLabel(List<FileSheet> files, Guid id)
    {
        if (files.Find(f => f.Id == id) is not { } file)
            return "";

        return file.Size > 0 && files.Count(f => f.Title == file.Title) > 1
            ? $"{file.Title}, {PlaybackReleaseLabelHelper.FormatSize(file.Size)}"
            : file.Title;
    }

    private static string GetTitle(VideoResolutionIdentifier? resolution, VideoFileMetadataDto? video, string? name)
    {
        if (resolution is not { } value)
            return name ?? "-";

        var codec = video?.VideoTracks.FirstOrDefault()?.Codec;
        var label = PlaybackReleaseLabelHelper.FormatResolution(value);
        return string.IsNullOrWhiteSpace(codec) ? label : $"{label} {NativePlaybackStatsFormatting.ShortCodec(codec)}";
    }

    private string GetFacts(long size, string? extension, TimeSpan? duration, long? videoBitrate)
    {
        var facts = new List<string>();

        if (size > 0)
            facts.Add(PlaybackReleaseLabelHelper.FormatSize(size));
        if (duration is { TotalMinutes: >= 1 } length)
            facts.Add(length.TotalHours >= 1
                ? string.Format(S["DurationHoursMinutes"], (int)length.TotalHours, length.Minutes)
                : string.Format(S["DurationMinutes"], length.Minutes));
        if (!string.IsNullOrWhiteSpace(extension))
            facts.Add(extension.TrimStart('.').ToUpperInvariant());

        // Many files do not say the bitrate of their picture: the average of the file stands in for it.
        var bitrate = videoBitrate is > 0
            ? videoBitrate.Value
            : duration is { TotalSeconds: > 0 } played ? size * 8 / played.TotalSeconds : 0;
        if (bitrate > 0)
            facts.Add(string.Format(CultureInfo.CurrentCulture, "{0:0.#} Mbps", bitrate / 1_000_000d));

        return string.Join(", ", facts);
    }

    private async Task ReIdentifyFile(Guid fileId)
    {
        if (OnReIdentifyFile.HasDelegate)
        {
            await OnReIdentifyFile.InvokeAsync(fileId);
        }
        Dialog.Close(K7DialogResult.Ok(true));
    }

    private sealed record FileSheet(
        Guid Id,
        string Title,
        string Facts,
        string? Origin,
        bool IsRemote,
        long Size,
        VideoFileMetadataDto? Metadata);
}
