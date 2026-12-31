using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Pages.Admin.Dialogs;

public partial class BackgroundTasksHelpDialog
{
    private static readonly string[] CatalogTaskNames =
    [
        "IndexLibraryFilesCommand",
        "CreateMediaCommand",
        "RematchLibraryMediaCommand",
        "RefreshMediaMetadatasCommand",
        "CreateFileMetadatasCommand",
        "ExtractChaptersCommand",
        "ComputeHlsSegmentsCommand",
        "PreExtractSubtitlesCommand",
        "DetectMediaSegmentsCommand",
        "ExtractSerieThemeSongCommand",
        "AnalyzeMusicTrackAudioCommand"
    ];

    private static readonly BackgroundTaskWorkClass[] WorkClasses =
    [
        BackgroundTaskWorkClass.CriticalProbe,
        BackgroundTaskWorkClass.CriticalLink,
        BackgroundTaskWorkClass.CriticalEnrich,
        BackgroundTaskWorkClass.Prepare,
        BackgroundTaskWorkClass.Polish
    ];

    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = default!;

    [Inject] private IBackgroundTaskService BackgroundTaskService { get; set; } = default!;
    [Inject] private IStringLocalizer<AdminBackgroundTasksPanel> TasksL { get; set; } = default!;

    private readonly CancellationTokenSource _cts = new();
    private IReadOnlyList<MetadataProviderStatsDto> _providers = [];

    private IReadOnlyList<string> TaskCatalog => CatalogTaskNames;

    private IReadOnlyList<BackgroundTaskWorkClass> WorkClassCatalog => WorkClasses;

    protected override async Task OnInitializedAsync()
    {
        try
        {
            _providers = (await BackgroundTaskService.GetSettingsAsync(_cts.Token)).MetadataProviders;
        }
        catch
        {
            // The help reads without the state of the providers.
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }

    private string GetProviderLabel(string provider) => provider switch
    {
        "tmdb" => "TMDb",
        "tvdb" => "TheTVDB",
        "musicbrainz" => "MusicBrainz",
        "wikidata" => "Wikidata",
        "wikimedia" => "Wikimedia",
        "coverart" => "Cover Art Archive",
        "lrclib" => "LRCLIB",
        "auto" => L["ProviderAuto"],
        "local" => L["ProviderLocal"],
        _ => provider
    };

    private string GetProviderState(MetadataProviderStatsDto provider) => provider switch
    {
        { CooldownUntil: { } until } => string.Format(L["ProviderPaused"], until.LocalDateTime.ToString("t")),
        { ActiveCount: 0, PendingCount: 0 } => L["ProviderIdle"],
        _ => string.Format(L["ProviderActivity"], provider.ActiveCount, provider.PendingCount)
    };

    private void Close() => Dialog.Cancel();

    private string GetTaskTypeLabel(string taskName) =>
        BackgroundTaskLabelHelper.GetTaskTypeLabel(TasksL, taskName);

    private string GetWorkClassLabel(BackgroundTaskWorkClass workClass) =>
        BackgroundTaskLabelHelper.GetWorkClassLabel(TasksL, workClass);

    private string GetWorkClassHelp(BackgroundTaskWorkClass workClass) =>
        L[$"WorkClassHelp_{workClass}"];

    private string GetTaskHelp(string taskName) =>
        L[$"TaskHelp_{taskName}"];
}
