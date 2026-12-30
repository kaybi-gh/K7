using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Requests;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Dialogs;

public partial class CreatePlaylistDialog
{
    [Inject] private IPlaylistService K7ServerService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = default!;

    [Parameter]
    public MediaType? DefaultMediaType { get; set; }

    private string _title = "";
    private string? _description;
    private MediaType _mediaType = MediaType.MusicTrack;
    private VisibilityScope _visibilityScope = VisibilityScope.Nobody;
    private bool _isSubmitting;

    private IReadOnlyList<ButtonGroupOption<MediaType>> MediaTypeOptions =>
    [
        new(MediaType.MusicTrack, S["MediaTypeMusic"]),
        new(MediaType.Movie, S["MediaTypeMovies"]),
        new(MediaType.SerieEpisode, S["MediaTypeSeries"])
    ];

    protected override void OnParametersSet()
    {
        if (DefaultMediaType.HasValue)
            _mediaType = DefaultMediaType.Value;
    }

    private void Cancel() => Dialog.Cancel();

    private async Task SubmitAsync()
    {
        if (string.IsNullOrWhiteSpace(_title)) return;

        _isSubmitting = true;
        try
        {
            var id = await K7ServerService.CreatePlaylistAsync(new CreatePlaylistRequest
            {
                Title = _title.Trim(),
                Description = string.IsNullOrWhiteSpace(_description) ? null : _description.Trim(),
                MediaType = _mediaType,
                VisibilityScope = _visibilityScope
            });

            Snackbar.Add(L["Created"], K7Severity.Success);
            Dialog.Close(K7DialogResult.Ok(id));
        }
        catch
        {
            Snackbar.Add(L["Error"], K7Severity.Error);
        }
        finally
        {
            _isSubmitting = false;
        }
    }
}
