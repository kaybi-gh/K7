using System.Globalization;
using System.Net;
using System.Text;
using K7.Clients.Shared.Interfaces;
using K7.Shared.Dtos;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using K7.Server.Domain.Enums;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Components.Retrospectives;

public partial class RetrospectiveView : IAsyncDisposable
{
    // Under this many different artworks a mosaic looks empty: the slide keeps a single one.
    private const int MosaicMinImages = 6;

    // Divides by the six, four and three columns the mosaic has from wide to narrow screens.
    private const int MosaicTiles = 24;

    // A slide holds a few sentences, and a single fact is not worth a slide.
    private const int MaxFacts = 4;
    private const int MinFacts = 2;
    private const int MaxDistinctions = 2;

    private readonly Dictionary<Guid, string?> _audioUrls = [];
    private List<string> _mosaic = [];
    private List<RetrospectiveFactDto> _facts = [];
    private List<(string Name, string Detail)> _distinctions = [];
    private List<Slide> _slides = [];
    private List<string> _titles = [];
    private List<(string Label, string Value)> _recap = [];
    private List<double> _hourPlays = [];
    private List<double> _dayPlays = [];
    private List<double> _monthHours = [];
    private RetrospectiveMonthDto _peakMonth = new();
    private RetrospectiveDto? _built;
    private int _index;
    private int _peakHour;
    private int _peakDay;
    private int _peakMonthIndex;
    private bool _soundOn;
    private string? _audioUrl;
    private double _volume = 1;
    private bool _volumeSliderVisible;
    private bool _disposed;
    private DeviceType _deviceType;
    private ElementReference _audio;
    private (string? Url, double Volume) _playing;
    private IJSObjectReference? _module;
    private CancellationTokenSource? _volumeSliderHideCts;

    [Inject] private IK7ServerService ServerService { get; set; } = default!;
    [Inject] private IAudioPlayerService AudioPlayer { get; set; } = default!;
    [Inject] private IDeviceService DeviceService { get; set; } = default!;
    [Inject] private IJSRuntime JSRuntime { get; set; } = default!;
    [Inject] private IMediaService MediaService { get; set; } = default!;
    [Inject] private IStreamUriService StreamUriService { get; set; } = default!;

    [Parameter, EditorRequired] public RetrospectiveDto Retrospective { get; set; } = default!;

    /// <summary>
    /// Offers a muted-by-default sound button that plays an extract of the track a slide is
    /// about. Only the owner's own view can: a shared retrospective carries no media id.
    /// </summary>
    [Parameter] public bool AllowSound { get; set; }

    /// <summary>When set, the view offers a share button (toolbar and last slide).</summary>
    [Parameter] public EventCallback OnShare { get; set; }

    /// <summary>Controls of the page shown first in the toolbar of the story (the year, for one).</summary>
    [Parameter] public RenderFragment? ToolbarContent { get; set; }

    private bool IsOwn => string.IsNullOrWhiteSpace(Retrospective.OwnerDisplayName);

    private bool CanPlaySound => AllowSound && _slides.Any(slide => GetSoundTrack(slide)?.Id is not null);

    private string Title => Retrospective.Year is { } year
        ? Plain("KickerYear", FormatYear(year))
        : Plain("KickerPeriod", FormatDay(Retrospective.From), FormatDay(Retrospective.To));

    /// <summary>Name of the story in its bar: "Retrospective 2025", with the owner on someone else's.</summary>
    private string StoryTitle => Retrospective.Year is { } year
        ? Plain("StoryTitle", FormatYear(year))
        : Plain("StoryTitlePeriod");

    protected override async Task OnInitializedAsync()
    {
        // The extract starts where the music player is set, and never changes it back.
        _volume = Math.Clamp(AudioPlayer.Volume, 0, 1);
        _deviceType = await DeviceService.GetDeviceTypeAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        var wanted = (Url: _soundOn ? _audioUrl : null, Volume: _volume);
        if (wanted == _playing)
            return;

        _playing = wanted;
        if (wanted.Url is null)
            return;

        try
        {
            _module ??= await JSRuntime.InvokeAsync<IJSObjectReference>(
                "import", "./_content/K7.Clients.Shared.UI/js/retrospective.js");
            await _module.InvokeVoidAsync("play", _audio, wanted.Volume);
        }
        catch (JSException)
        {
            // The sound is an extra: the story reads the same without it.
        }
        catch (JSDisconnectedException)
        {
        }
    }

    protected override void OnParametersSet()
    {
        if (ReferenceEquals(_built, Retrospective))
            return;

        _built = Retrospective;
        _index = 0;
        _audioUrl = null;

        _hourPlays = Retrospective.PlaysByHour.Select(v => (double)v).ToList();
        _dayPlays = Retrospective.PlaysByDayOfWeek.Select(v => (double)v).ToList();
        _peakHour = IndexOfMax(_hourPlays);
        _peakDay = IndexOfMax(_dayPlays);

        _monthHours = Retrospective.Months.Select(m => m.Hours).ToList();
        _peakMonthIndex = IndexOfMax(_monthHours);
        _peakMonth = Retrospective.Months.Count > 0 ? Retrospective.Months[_peakMonthIndex] : new RetrospectiveMonthDto();

        _facts = PickFacts(Retrospective);
        _distinctions = BuildDistinctions(Retrospective);
        _slides = BuildSlides(Retrospective, _facts.Count);
        _titles = _slides.Select(slide => (string)L[$"Toc{slide}"]).ToList();
        _recap = BuildRecap(Retrospective);
        _mosaic = BuildMosaic(Retrospective);
    }

    /// <summary>
    /// Artworks of what marked the period, the best of each ranking first, repeated to fill
    /// the tiles. Every round starts two artworks further so that a column never repeats one.
    /// </summary>
    private List<string> BuildMosaic(RetrospectiveDto dto)
    {
        var rankings = new[]
        {
            dto.Music?.TopAlbums, dto.Video?.TopMovies, dto.Music?.TopArtists, dto.Video?.TopSeries, dto.Music?.TopTracks
        };

        var urls = new List<string>();
        var longest = rankings.Max(ranking => ranking?.Count ?? 0);
        for (var rank = 0; rank < longest; rank++)
        {
            foreach (var ranking in rankings)
            {
                if (ranking is not null && rank < ranking.Count && GetImageUrl(ranking[rank]) is { } url && !urls.Contains(url))
                    urls.Add(url);
            }
        }

        return urls.Count < MosaicMinImages
            ? []
            : Enumerable.Range(0, MosaicTiles).Select(i => urls[(i + 2 * (i / urls.Count)) % urls.Count]).ToList();
    }

    /// <summary>Slides about the whole period, not about one title: their backdrop is the mosaic.</summary>
    private bool UsesMosaic(Slide slide) =>
        _mosaic.Count > 0 && slide is Slide.Intro or Slide.Personality or Slide.Closing;

    /// <summary>
    /// The first facts, which are the rarest, one per title: an artist that is both a new
    /// favorite and a ritual is told once.
    /// </summary>
    private static List<RetrospectiveFactDto> PickFacts(RetrospectiveDto dto)
    {
        var facts = dto.Facts
            .Where(fact => fact.Item is not null)
            .DistinctBy(fact => (fact.Item!.MediaType, fact.Item.Name, fact.Item.Subtitle))
            .Take(MaxFacts)
            .ToList();

        return facts.Count >= MinFacts ? facts : [];
    }

    private List<(string Name, string Detail)> BuildDistinctions(RetrospectiveDto dto)
    {
        if (dto.Reviews is not { } reviews)
            return [];

        return dto.Distinctions
            .Take(MaxDistinctions)
            .Select(distinction => (
                Name: (string)L[$"Distinction_{distinction}"],
                Detail: distinction switch
                {
                    RetrospectiveDistinction.Critic => string.Format(L["DistinctionReviews"], FormatNumber(reviews.Reviews)),
                    RetrospectiveDistinction.Rater => string.Format(L["DistinctionRatings"], FormatNumber(reviews.Ratings)),
                    _ => string.Format(L["DistinctionAverage"], FormatStars(reviews.AverageStars))
                }))
            .ToList();
    }

    private MarkupString ReviewsHeadline(RetrospectiveReviewsDto reviews) => (reviews.Ratings, reviews.Reviews) switch
    {
        ( > 0, > 0) => Rich("ReviewsHeadline", FormatNumber(reviews.Ratings), FormatNumber(reviews.Reviews)),
        ( > 0, _) => Rich("ReviewsHeadlineRatings", FormatNumber(reviews.Ratings)),
        _ => Rich("ReviewsHeadlineReviews", FormatNumber(reviews.Reviews))
    };

    private static string FactIcon(RetrospectiveFactKind kind) => kind switch
    {
        RetrospectiveFactKind.OnlyOne => Phosphor.Crown,
        RetrospectiveFactKind.Obsession => Phosphor.Fire,
        RetrospectiveFactKind.NewFavorite => Phosphor.Sparkle,
        RetrospectiveFactKind.SerieCompleted => Phosphor.CheckCircle,
        RetrospectiveFactKind.AgainstTheGrain => Phosphor.Scales,
        RetrospectiveFactKind.WeeklyRitual => Phosphor.CalendarCheck,
        RetrospectiveFactKind.Rewatch => Phosphor.ArrowsClockwise,
        RetrospectiveFactKind.TimeTravel => Phosphor.HourglassMedium,
        RetrospectiveFactKind.Faithful => Phosphor.Heart,
        RetrospectiveFactKind.Discography => Phosphor.Books,
        _ => Phosphor.Flag
    };

    /// <summary>The sentence of a fact. What its values hold is told on <see cref="RetrospectiveFactDto"/>.</summary>
    private MarkupString FactText(RetrospectiveFactDto fact)
    {
        var name = ItemLabel(fact.Item!);
        var count = FormatNumber((int)fact.Value);
        return fact.Kind switch
        {
            RetrospectiveFactKind.Obsession => Rich("Fact_Obsession", name, count, FormatNumber((int)fact.OtherValue)),
            RetrospectiveFactKind.AgainstTheGrain =>
                Rich("Fact_AgainstTheGrain", name, FormatStars(fact.Value), FormatStars(fact.OtherValue)),
            RetrospectiveFactKind.WeeklyRitual =>
                Rich("Fact_WeeklyRitual", name, DayName((int)fact.Value), FormatNumber((int)fact.OtherValue)),
            RetrospectiveFactKind.TimeTravel when fact.OtherItem is { } newest =>
                Rich("Fact_TimeTravel", name, FormatYear((int)fact.Value), ItemLabel(newest), FormatYear((int)fact.OtherValue)),
            RetrospectiveFactKind.Bookends when fact.OtherItem is { } last =>
                Rich("Fact_BookendsBoth", name, FormatDate(fact.Date), ItemLabel(last)),
            RetrospectiveFactKind.Bookends => Rich("Fact_Bookends", name, FormatDate(fact.Date)),
            _ => Rich($"Fact_{fact.Kind}", name, count)
        };
    }

    private static string FormatDate(DateOnly? date) => date is { } day ? FormatDay(day) : "";

    private static string FormatStars(double stars) => stars.ToString("0.#", CultureInfo.CurrentCulture);

    private static List<Slide> BuildSlides(RetrospectiveDto dto, int factCount)
    {
        var slides = new List<Slide>();
        if (dto.IsEmpty)
            return slides;

        slides.Add(Slide.Intro);
        if (dto.Personality is not null)
            slides.Add(Slide.Personality);
        if (dto.PlaysByHour.Count > 0 && dto.PlaysByDayOfWeek.Count > 0)
            slides.Add(Slide.Rhythm);
        if (dto.Months.Count > 1)
            slides.Add(Slide.Months);

        if (dto.Music is { } music)
        {
            if (music.TopTracks.Count > 0)
                slides.Add(Slide.Tracks);
            if (music.TopArtists.Count > 0 || music.TopAlbums.Count > 0)
                slides.Add(Slide.Artists);
            if (music.TopGenres.Count > 0)
                slides.Add(Slide.MusicGenres);
            if (music.MostRepeated is not null || music.LateNightTrack is not null)
                slides.Add(Slide.MusicMoments);
        }

        if (dto.Video is { } video)
        {
            slides.Add(Slide.Video);
            if (video.TopGenres.Count > 0 || video.TopDirectors.Count > 0 || video.TopActors.Count > 0)
                slides.Add(Slide.VideoTastes);
            if (video.BiggestBinge is not null || video.SharedPercent > 0 || video.AverageReleaseYear is not null)
                slides.Add(Slide.VideoMoments);
        }

        if (dto.Reviews is { Ratings: > 0 } or { Reviews: > 0 })
            slides.Add(Slide.Reviews);
        if (factCount > 0)
            slides.Add(Slide.Facts);

        slides.Add(Slide.Closing);
        return slides;
    }

    private List<(string Label, string Value)> BuildRecap(RetrospectiveDto dto)
    {
        var recap = new List<(string, string)>();
        void Add(string key, RetrospectiveItemDto? item)
        {
            if (item is not null)
                recap.Add((L[key], ItemLabel(item)));
        }

        Add("RecapTrack", dto.Music?.TopTracks.FirstOrDefault());
        Add("RecapArtist", dto.Music?.TopArtists.FirstOrDefault());
        Add("RecapAlbum", dto.Music?.TopAlbums.FirstOrDefault());
        Add("RecapMovie", dto.Video?.TopMovies.FirstOrDefault());
        Add("RecapSerie", dto.Video?.TopSeries.FirstOrDefault());
        if (dto.Personality is { } personality)
            recap.Add((L["TocPersonality"], L[$"Personality_{personality}"]));

        return recap;
    }

    /// <summary>The item a slide is about: its artwork is the backdrop of the slide.</summary>
    private RetrospectiveItemDto? GetHeroItem(Slide slide) => slide switch
    {
        Slide.Intro or Slide.Closing => Retrospective.Music?.TopTracks.FirstOrDefault() ?? TopVideoItem(Retrospective.Video),
        Slide.Months => _peakMonth.TopTrack,
        Slide.Tracks => Retrospective.Music?.TopTracks.FirstOrDefault(),
        Slide.Artists => Retrospective.Music?.TopArtists.FirstOrDefault(),
        Slide.MusicGenres => Retrospective.Music?.TopAlbums.FirstOrDefault(),
        Slide.MusicMoments => Retrospective.Music?.MostRepeated?.Track ?? Retrospective.Music?.LateNightTrack,
        Slide.Video => TopVideoItem(Retrospective.Video),
        Slide.VideoTastes => Retrospective.Video?.TopSeries.FirstOrDefault() ?? Retrospective.Video?.TopMovies.FirstOrDefault(),
        Slide.VideoMoments => Retrospective.Video?.BiggestBinge?.Serie,
        Slide.Reviews => Retrospective.Reviews?.Highest?.Items.FirstOrDefault() ?? Retrospective.Reviews?.Lowest?.Items.FirstOrDefault(),
        Slide.Facts => _facts.FirstOrDefault()?.Item,
        _ => null
    };

    private string? GetBackdropUrl(Slide slide) => GetHeroItem(slide) is { } item ? GetImageUrl(item) : null;

    /// <summary>The track heard on a slide when the sound is on.</summary>
    private RetrospectiveItemDto? GetSoundTrack(Slide slide) => slide switch
    {
        Slide.Intro or Slide.Tracks or Slide.Closing => Retrospective.Music?.TopTracks.FirstOrDefault(),
        Slide.Months => _peakMonth.TopTrack,
        Slide.MusicMoments => Retrospective.Music?.MostRepeated?.Track ?? Retrospective.Music?.LateNightTrack,
        _ => null
    };

    private static RetrospectiveItemDto? TopVideoItem(RetrospectiveVideoDto? video) =>
        video is null
            ? null
            : new[] { video.TopMovies.FirstOrDefault(), video.TopSeries.FirstOrDefault() }
                .Where(item => item is not null)
                .MaxBy(item => item!.Hours);

    private async Task OnIndexChangedAsync(int index)
    {
        _index = index;
        await UpdateSoundAsync();
    }

    private async Task ToggleSoundAsync()
    {
        _soundOn = !_soundOn;
        if (_soundOn && _volume <= 0)
            _volume = 0.5;

        await UpdateSoundAsync();
    }

    /// <summary>Moving the slider is asking for sound: it turns it on, and down to zero turns it off.</summary>
    private async Task SetVolumeAsync(double volume)
    {
        _volume = Math.Clamp(volume, 0, 1);
        var soundOn = _volume > 0;
        if (soundOn == _soundOn)
            return;

        _soundOn = soundOn;
        await UpdateSoundAsync();
    }

    private string GetVolumeIcon() => _soundOn switch
    {
        false => Phosphor.SpeakerSlash,
        true when _volume < 0.5 => Phosphor.SpeakerLow,
        _ => Phosphor.SpeakerHigh
    };

    private void ShowVolumeSlider(MouseEventArgs args)
    {
        _volumeSliderHideCts?.Cancel();
        _volumeSliderVisible = true;
    }

    private void HideVolumeSlider(MouseEventArgs args) => _ = HideVolumeSliderAsync();

    /// <summary>The slider stays a moment after the pointer left: the way from the button to it crosses a gap.</summary>
    private async Task HideVolumeSliderAsync()
    {
        _volumeSliderHideCts?.Cancel();
        _volumeSliderHideCts?.Dispose();
        var cts = _volumeSliderHideCts = new CancellationTokenSource();
        try
        {
            await Task.Delay(500, cts.Token);
            if (_disposed)
                return;

            _volumeSliderVisible = false;
            StateHasChanged();
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>
    /// Points the audio element at the track of the slide in front. The stream is opened
    /// like any other, but nothing reports progress on it: it never becomes a play.
    /// </summary>
    private async Task UpdateSoundAsync()
    {
        if (!_soundOn || _index >= _slides.Count || GetSoundTrack(_slides[_index])?.Id is not { } trackId)
        {
            // A slide without a track keeps what is playing: silence between two slides
            // about the same track would be worse than the track going on.
            if (!_soundOn)
                _audioUrl = null;
            return;
        }

        if (!_audioUrls.TryGetValue(trackId, out var url))
        {
            url = await ResolveAudioUrlAsync(trackId);
            _audioUrls[trackId] = url;
        }

        if (url is not null)
            _audioUrl = url;
    }

    private async Task<string?> ResolveAudioUrlAsync(Guid trackId)
    {
        try
        {
            var media = await MediaService.GetMediaAsync(trackId);
            if (media?.IndexedFiles?.FirstOrDefault() is not { } file)
                return null;

            var session = await StreamUriService.GetOrCreateSessionAsync(file.Id);
            return session.Source?.Uri?.AbsoluteUri;
        }
        catch (Exception)
        {
            // The sound is an extra: a track that cannot be streamed stays silent.
            return null;
        }
    }

    private string? GetImageUrl(RetrospectiveItemDto item)
    {
        if (string.IsNullOrWhiteSpace(item.ImageUrl))
            return null;

        return Uri.TryCreate(item.ImageUrl, UriKind.Absolute, out var absolute) && absolute.Scheme.StartsWith("http", StringComparison.Ordinal)
            ? absolute.AbsoluteUri
            : ServerService.GetAbsoluteUri(item.ImageUrl)?.AbsoluteUri;
    }

    private Row ToRow(RetrospectiveItemDto item) =>
        new(item.Name, item.Subtitle, FormatNumber(item.PlayCount), item.PlayCount, GetImageUrl(item));

    private static Row ToRow(RetrospectiveShareDto share) =>
        new(share.Name, null, FormatPercent(share.Percent), share.Percent, null);

    private static Row ToRow(TitleCountStatDto stat) =>
        new(stat.Name, null, FormatNumber(stat.TitleCount), stat.TitleCount, null);

    /// <summary>
    /// A sentence addressed to the reader on their own retrospective ("Your ...") and told
    /// in the third person on someone else's ("... of Ada"): the second wording is the
    /// resource named "{key}Other". The owner's name is always argument zero.
    /// </summary>
    private string Plain(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, Template(key), [Retrospective.OwnerDisplayName ?? "", .. args]);

    private string Say(string key) => Plain(key, FormatPeriod());

    /// <summary>Same as <see cref="Plain"/>, with the figures and names of the sentence set in bold.</summary>
    private MarkupString Rich(string key, params object[] args)
    {
        var encoded = new List<object> { WebUtility.HtmlEncode(Retrospective.OwnerDisplayName ?? "") };
        encoded.AddRange(args.Select(arg =>
            (object)$"<strong>{WebUtility.HtmlEncode(Convert.ToString(arg, CultureInfo.CurrentCulture))}</strong>"));

        return new MarkupString(string.Format(CultureInfo.CurrentCulture, WebUtility.HtmlEncode(Template(key)), [.. encoded]));
    }

    private string Template(string key)
    {
        if (!IsOwn)
        {
            var other = L[$"{key}Other"];
            if (!other.ResourceNotFound)
                return Elide(other.Value);
        }

        return L[key].Value;
    }

    /// <summary>
    /// French drops the vowel of "de" and "que" before a name that starts with one
    /// ("l'annee d'Ada"): the sentences are written with the full word and fixed here.
    /// </summary>
    private string Elide(string template)
    {
        if (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "fr"
            || Retrospective.OwnerDisplayName is not { Length: > 0 } name
            || !"aeiouyh".Contains(char.ToLowerInvariant(name.Normalize(NormalizationForm.FormD)[0])))
        {
            return template;
        }

        return template.Replace(" de {0}", " d'{0}", StringComparison.Ordinal)
            .Replace(" que {0}", " qu'{0}", StringComparison.Ordinal);
    }

    private string FormatPeriod() => Retrospective.Year is { } year
        ? FormatYear(year)
        : $"{FormatDay(Retrospective.From)} - {FormatDay(Retrospective.To)}";

    private static string ItemLabel(RetrospectiveItemDto item) =>
        string.IsNullOrWhiteSpace(item.Subtitle) ? item.Name : $"{item.Name} - {item.Subtitle}";

    private static string FormatNumber(int value) => value.ToString("N0", CultureInfo.CurrentCulture);

    private static string FormatYear(int year) => year.ToString(CultureInfo.InvariantCulture);

    private static string FormatHours(double hours) =>
        hours.ToString(hours >= 10 ? "N0" : "0.#", CultureInfo.CurrentCulture);

    private static string FormatPercent(double percent) =>
        (percent / 100).ToString("P0", CultureInfo.CurrentCulture);

    private static string FormatDay(DateOnly date) => date.ToString("d MMMM yyyy", CultureInfo.CurrentCulture);

    private static string MonthName(RetrospectiveMonthDto month) =>
        month.Month is >= 1 and <= 12 ? CultureInfo.CurrentCulture.DateTimeFormat.GetMonthName(month.Month) : "";

    private string HourLabel(int hour) => string.Format(L["HourLabel"], hour);

    // The seven values start on Monday.
    private static string DayName(int index) =>
        CultureInfo.CurrentCulture.DateTimeFormat.GetDayName((DayOfWeek)((index + 1) % 7));

    // Every sixth hour is named: more would not fit under thin columns.
    private string HourAxisLabel(int hour) => hour % 6 == 0 ? HourLabel(hour) : "";

    private static string DayAxisLabel(int index) =>
        CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedDayName((DayOfWeek)((index + 1) % 7));

    private string MonthAxisLabel(int index) =>
        index < Retrospective.Months.Count && Retrospective.Months[index].Month is >= 1 and <= 12
            ? CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedMonthName(Retrospective.Months[index].Month)
            : "";

    private static int IndexOfMax(IReadOnlyList<double> values)
    {
        var best = 0;
        for (var i = 1; i < values.Count; i++)
        {
            if (values[i] > values[best])
                best = i;
        }

        return best;
    }

    /// <summary>Width of a bar in tenths of the longest one. Anything counted shows at least one tenth.</summary>
    private static string WidthClass(double value, double max) => $"retro-bar--w{Tenths(value, max)}";

    private static string HeightClass(double value, double max) => $"retro-chart__column--h{Tenths(value, max)}";

    private static int Tenths(double value, double max) =>
        value <= 0 || max <= 0 ? 0 : Math.Clamp((int)Math.Ceiling(value / max * 10), 1, 10);

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        _volumeSliderHideCts?.Cancel();
        _volumeSliderHideCts?.Dispose();
        GC.SuppressFinalize(this);
        if (_module is null)
            return;

        try
        {
            await _module.DisposeAsync();
        }
        catch (JSDisconnectedException)
        {
        }
    }

    private sealed record Row(string Name, string? Detail, string Value, double Weight, string? ImageUrl);

    private enum Slide
    {
        Intro,
        Personality,
        Rhythm,
        Months,
        Tracks,
        Artists,
        MusicGenres,
        MusicMoments,
        Video,
        VideoTastes,
        VideoMoments,
        Reviews,
        Facts,
        Closing
    }
}
