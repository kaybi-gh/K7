using System.Security.Cryptography;
using K7.Demo.Capture;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Devices;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Dtos.Requests;
using OperatingSystem = K7.Server.Domain.Enums.OperatingSystem;

namespace K7.Demo.Local;

/// <summary>
/// Gives the local server some life: accounts, devices, history, reviews and requests. Runs on
/// every start, on a fresh copy of the snapshot, so its dates always count back from today.
/// </summary>
internal static class DemoSeeder
{
    // Films in the public domain, asked for by their TMDb number.
    private const string Metropolis = "19";
    private const string Nosferatu = "653";
    private const string TheGeneral = "961";

    public static string NewPassword() => $"{Convert.ToHexString(RandomNumberGenerator.GetBytes(16))}-aZ9";

    public static async Task SeedAsync(
        DemoAccount admin, IReadOnlyList<string> hiddenSeries, CancellationToken cancellationToken = default)
    {
        Console.WriteLine("SEED accounts, devices, history, reviews and requests");
        using var alex = await DemoClient.SignInAsync(LocalServer.Url, admin, cancellationToken);

        var movies = await GetMediasAsync<LiteMovieDto>(alex, MediaType.Movie, cancellationToken);
        var episodes = (await GetMediasAsync<LiteSerieEpisodeDto>(alex, MediaType.SerieEpisode, cancellationToken))
            .OrderBy(e => e.SeasonNumber).ThenBy(e => e.EpisodeNumber).ToList();
        var tracks = await GetMediasAsync<LiteMusicTrackDto>(alex, MediaType.MusicTrack, cancellationToken);
        if (movies.Count == 0 || episodes.Count == 0 || tracks.Count == 0)
        {
            throw new DemoException(
                $"The snapshot has {movies.Count} movies, {episodes.Count} episodes and {tracks.Count} tracks. Run again with --rebuild.");
        }

        await HideSeriesAsync(alex, hiddenSeries, cancellationToken);

        var settings = await alex.Api.GetDiscoverySettingsAsync(cancellationToken);
        await alex.Api.UpdateDiscoverySettingsAsync(
            settings with { DiscoverEnabled = true, RequestsEnabled = true, IssuesEnabled = true }, cancellationToken);

        var camilleAccount = await CreateAccountAsync(alex, "Camille", cancellationToken);
        var samAccount = await CreateAccountAsync(alex, "Sam", cancellationToken);
        using var camille = await DemoClient.SignInAsync(LocalServer.Url, camilleAccount, cancellationToken);
        using var sam = await DemoClient.SignInAsync(LocalServer.Url, samAccount, cancellationToken);

        var livingRoom = await AddDeviceAsync(alex, "Living room TV", DeviceType.TV, OperatingSystem.Android, "com.android.vending", cancellationToken);
        var phone = await AddDeviceAsync(alex, "Alex's phone", DeviceType.Phone, OperatingSystem.Android, "com.android.vending", cancellationToken);
        var tablet = await AddDeviceAsync(camille, "Camille's tablet", DeviceType.Tablet, OperatingSystem.Android, null, cancellationToken);
        var desktop = await AddDeviceAsync(sam, "Office PC", DeviceType.Desktop, OperatingSystem.Windows, null, cancellationToken);

        var bunny = Find(movies, "Big Buck Bunny");
        var sintel = Find(movies, "Sintel");
        var spriteFright = Find(movies, "Sprite Fright");
        var pioneerOne = episodes.Where(e => e.SerieTitle?.Contains("Pioneer One", StringComparison.OrdinalIgnoreCase) is true).ToList();

        // Alex is in the middle of a film and of a series: both show in "Continue watching".
        await AddHistoryAsync(alex, livingRoom, phone, tracks,
        [
            new Played(bunny.Id, DaysAgo: 12, Seconds: 596),
            .. pioneerOne.Take(2).Select((e, index) => new Played(e.Id, DaysAgo: 4 - index, Seconds: 2100)),
            new Played(spriteFright.Id, DaysAgo: 1, Seconds: 627, Progress: 0.4)
        ], seed: 1, cancellationToken);
        await AddHistoryAsync(camille, tablet, tablet, tracks,
        [
            new Played(sintel.Id, DaysAgo: 9, Seconds: 888),
            new Played(spriteFright.Id, DaysAgo: 20, Seconds: 627),
            .. pioneerOne.Select((e, index) => new Played(e.Id, DaysAgo: 30 - index, Seconds: 2100))
        ], seed: 2, cancellationToken, administrator: alex);
        await AddHistoryAsync(sam, desktop, desktop, tracks,
        [
            new Played(sintel.Id, DaysAgo: 3, Seconds: 888),
            new Played(bunny.Id, DaysAgo: 40, Seconds: 596)
        ], seed: 3, cancellationToken, administrator: alex);

        await ReviewAsync(alex, bunny.Id, 8, "Still the best way to test a new TV.", cancellationToken);
        await ReviewAsync(camille, sintel.Id, 9, "Beautiful, and the ending stays with you.", cancellationToken);
        await ReviewAsync(sam, sintel.Id, 8, "The dragon alone is worth it.", cancellationToken);
        await ReviewAsync(camille, spriteFright.Id, 8, "Funny and a little cruel.", cancellationToken);

        // These need the metadata provider: without a network the captures go on without them.
        await RequestAsync(camille, Metropolis, cancellationToken);
        await RequestAsync(camille, Nosferatu, cancellationToken);
        await RequestAsync(sam, TheGeneral, cancellationToken);
    }

    private static async Task<List<T>> GetMediasAsync<T>(DemoClient client, MediaType type, CancellationToken cancellationToken)
        where T : LiteMediaDto
    {
        var page = await client.Api.GetLiteMediasAsync(new GetMediasWithPaginationQuery
        {
            PageNumber = 1,
            PageSize = 100,
            MediaTypes = [type]
        }, cancellationToken);
        return page?.Items?.OfType<T>().ToList() ?? [];
    }

    private static async Task HideSeriesAsync(DemoClient admin, IReadOnlyList<string> titles, CancellationToken cancellationToken)
    {
        if (titles.Count == 0)
            return;

        var hidden = (await GetMediasAsync<LiteSerieDto>(admin, MediaType.Serie, cancellationToken))
            .Where(serie => titles.Any(title => serie.Title?.Contains(title, StringComparison.OrdinalIgnoreCase) is true))
            .Select(serie => serie.Id)
            .ToList();
        var user = await admin.Api.GetCurrentUserAsync(cancellationToken);
        await admin.Api.UpdateUserMediaExclusionsAsync(
            user!.Id, new UpdateUserMediaExclusionsRequest { ExcludedMediaIds = hidden }, cancellationToken);
    }

    private static LiteMovieDto Find(List<LiteMovieDto> movies, string title) =>
        movies.FirstOrDefault(m => m.Title?.Contains(title, StringComparison.OrdinalIgnoreCase) is true)
        ?? throw new DemoException($"{title} is not in the snapshot. Run again with --rebuild.");

    private static async Task<DemoAccount> CreateAccountAsync(DemoClient admin, string name, CancellationToken cancellationToken)
    {
        var account = new DemoAccount(name, NewPassword());
        await admin.Api.CreateUserAsync(
            new CreateUserRequest { Username = name, Password = account.Password, Role = Roles.User }, cancellationToken);
        return account;
    }

    private static async Task<Guid> AddDeviceAsync(
        DemoClient client, string name, DeviceType type, OperatingSystem system, string? installSource, CancellationToken cancellationToken)
    {
        var id = await client.Api.CreateDeviceAsync(new CreateDeviceRequest
        {
            DeviceUniqueId = $"demo-{name}",
            DeviceName = name,
            ClientType = ClientType.Native,
            DeviceType = type,
            OperatingSystem = system,
            NativeDeviceDetails = new NativeDeviceDetailsDto { RawName = name },
            PlaybackCapabilities = new CreateDeviceRequestPlaybackCapibilities { SupportsHDR = type is DeviceType.TV },
            AppVersion = typeof(DemoSeeder).Assembly.GetName().Version?.ToString(3),
            InstallSource = installSource
        }, cancellationToken);
        await client.Api.AttachCurrentUserToDeviceAsync(id, cancellationToken);
        return id;
    }

    private static async Task AddHistoryAsync(
        DemoClient client,
        Guid videoDevice,
        Guid musicDevice,
        List<LiteMusicTrackDto> tracks,
        IReadOnlyList<Played> videos,
        int seed,
        CancellationToken cancellationToken,
        DemoClient? administrator = null)
    {
        var user = await client.Api.GetCurrentUserAsync(cancellationToken)
            ?? throw new DemoException("The account cannot read its own profile.");

        // The same evenings of music on every run, over the last three months.
        var random = new Random(seed);
        var music = Enumerable.Range(0, 60).Select(_ =>
        {
            var track = tracks[random.Next(tracks.Count)];
            return new Played(track.Id, random.Next(0, 90), track.Duration ?? 180, Hour: random.Next(17, 23), Minute: random.Next(60));
        });
        var played = videos.Select(v => (Item: v, Device: videoDevice))
            .Concat(music.Select(m => (Item: m, Device: musicDevice)))
            .Select(p => (p.Item, p.Device, Start: p.Item.StartedAt()))
            .ToList();

        var importer = administrator ?? client;
        await importer.PostAsync($"api/users/{user.Id}/playback-sessions/bulk", new BulkCreatePlaybackSessionsRequest
        {
            Items = played.Select(p => new BulkCreatePlaybackSessionsRequest.PlaybackSessionItem
            {
                MediaId = p.Item.MediaId,
                StartedAt = p.Start,
                DurationSeconds = p.Item.Seconds * p.Item.Progress,
                IsCompleted = p.Item.IsCompleted,
                DeviceId = p.Device
            }).ToList()
        }, cancellationToken);
        await importer.PostAsync($"api/users/{user.Id}/media-states/bulk", new BulkUpsertMediaStatesRequest
        {
            Items = played.GroupBy(p => p.Item.MediaId).Select(plays =>
            {
                var last = plays.MaxBy(p => p.Start);
                return new BulkUpsertMediaStatesRequest.MediaStateItem
                {
                    MediaId = plays.Key,
                    PlayCount = plays.Count(p => p.Item.IsCompleted),
                    IsCompleted = last.Item.IsCompleted,
                    LastPlaybackPosition = last.Item.IsCompleted ? 0 : last.Item.Seconds * last.Item.Progress,
                    ProgressPercentage = last.Item.IsCompleted ? 0 : last.Item.Progress * 100,
                    LastInteractedAt = last.Start
                };
            }).ToList()
        }, cancellationToken);
    }

    private static Task ReviewAsync(DemoClient client, Guid mediaId, int rating, string text, CancellationToken cancellationToken) =>
        client.Api.UpsertMediaReviewAsync(mediaId, new UpsertMediaReviewRequest { Text = text, Rating = rating }, cancellationToken);

    private static async Task RequestAsync(DemoClient client, string tmdbId, CancellationToken cancellationToken)
    {
        try
        {
            await client.Api.CreateMediaRequestAsync(MediaType.Movie, tmdbId, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            Console.WriteLine($"  WARNING request {tmdbId} left out: {ex.Message}");
        }
    }

    private sealed record Played(Guid MediaId, int DaysAgo, double Seconds, double Progress = 1, int Hour = 20, int Minute = 30)
    {
        public bool IsCompleted => Progress >= 1;

        public DateTime StartedAt()
        {
            var start = DateTime.Today.AddDays(-DaysAgo).AddHours(Hour).AddMinutes(Minute);
            // Nothing is played later than now.
            return (start < DateTime.Now ? start : start.AddDays(-1)).ToUniversalTime();
        }
    }
}
