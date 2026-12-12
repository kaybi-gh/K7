using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Dtos.Requests;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Dialogs;

/// <summary>
/// Tells which episode of TheTVDB or TMDb an episode is, when the one of its own number is not:
/// a special numbered apart by each provider, an episode cut in two. The series is read again
/// on save, and the choice holds through the next refreshes.
/// </summary>
public partial class EpisodeMetadataSourceDialog
{
    // Minutes. Same bound as the server: within a fifth of the length, five minutes at least.
    private const int MinRuntimeTolerance = 5;

    [Inject] private IMediaService MediaService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = null!;
    [Parameter] public Guid EpisodeId { get; set; }

    private EpisodeMetadataSourceDto? _source;
    private EpisodeMetadataCandidateDto? _selected;
    private string? _provider;
    private int _season;
    private bool _loading = true;
    private bool _saving;

    protected override async Task OnInitializedAsync()
    {
        await LoadAsync(provider: null, season: null);
        if (_source is null)
            return;

        _selected = _source.Candidates.FirstOrDefault(IsCurrent);
    }

    private async Task LoadAsync(string? provider, int? season)
    {
        _loading = true;
        try
        {
            _source = await MediaService.GetEpisodeMetadataSourceAsync(EpisodeId, provider, season);
            _provider = _source?.ListedProviderName;
            _season = _source?.ListedSeasonNumber ?? 0;
        }
        catch (HttpRequestException)
        {
            Snackbar.Add(L["LoadFailed"], K7Severity.Error);
        }
        finally
        {
            _loading = false;
        }
    }

    private async Task OnProviderChangedAsync(string? provider)
    {
        _selected = null;
        await LoadAsync(provider, _season);
    }

    private async Task OnSeasonChangedAsync(int season)
    {
        if (season < 0)
            return;

        _selected = null;
        await LoadAsync(_provider, season);
    }

    private bool IsCurrent(EpisodeMetadataCandidateDto candidate) =>
        _source is not null
        && string.Equals(_provider, _source.SourceProviderName ?? _source.NumberingProviderName, StringComparison.OrdinalIgnoreCase)
        && candidate.SeasonNumber == (_source.SourceSeasonNumber ?? _source.SeasonNumber)
        && candidate.EpisodeNumber == (_source.SourceEpisodeNumber ?? _source.EpisodeNumber);

    private bool IsSelected(EpisodeMetadataCandidateDto candidate) =>
        _selected is not null
        && _selected.SeasonNumber == candidate.SeasonNumber
        && _selected.EpisodeNumber == candidate.EpisodeNumber;

    private bool MatchesFile(int runtime)
    {
        if (_source?.FileRuntime is not { } fileRuntime || runtime <= 0)
            return false;

        var tolerance = Math.Max(MinRuntimeTolerance, runtime / 5.0);
        return Math.Abs(fileRuntime - runtime) <= tolerance;
    }

    private static string ProviderLabel(string? provider) => provider?.ToLowerInvariant() switch
    {
        "tvdb" => "TheTVDB",
        "tmdb" => "TMDb",
        null => "-",
        _ => provider
    };

    private void Cancel() => Dialog.Cancel();

    private async Task SaveAsync()
    {
        if (_selected is null || string.IsNullOrWhiteSpace(_provider))
            return;

        await SendAsync(new SetEpisodeMetadataSourceRequest
        {
            ProviderName = _provider,
            SeasonNumber = _selected.SeasonNumber,
            EpisodeNumber = _selected.EpisodeNumber
        });
    }

    private Task ResetAsync() => SendAsync(new SetEpisodeMetadataSourceRequest());

    private async Task SendAsync(SetEpisodeMetadataSourceRequest request)
    {
        _saving = true;
        try
        {
            await MediaService.SetEpisodeMetadataSourceAsync(EpisodeId, request);
            Snackbar.Add(L["Saved"], K7Severity.Success);
            Dialog.Close(K7DialogResult.Ok(true));
        }
        catch (HttpRequestException)
        {
            Snackbar.Add(L["SaveFailed"], K7Severity.Error);
        }
        finally
        {
            _saving = false;
        }
    }
}
