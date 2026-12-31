using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Playwright;

namespace K7.Demo.Site;

/// <summary>The answers behind the pictures that need more than the library: discovery, requests and streams.</summary>
internal static partial class SiteShots
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    // Titles the server does not have, for Discover. Their posters are the discover-* drawings.
    private static readonly (string Key, string French, string English, int Year)[] _elsewhere =
    [
        ("lamp", "Le Dernier Lampadaire", "The Last Lamppost", 2026),
        ("mushroom", "Champignons de minuit", "Midnight Mushrooms", 2025),
        ("witch", "La Sorcière en retard", "The Late Witch", 2026),
        ("ghost", "Un fantôme en trop", "One Ghost Too Many", 2025),
        ("owl", "Le Phare aux hiboux", "Owl Lighthouse", 2024),
        ("monster", "Monstre cherche coloc", "Monster Seeks Roommate", 2026),
        ("forest", "La Forêt qui tousse", "The Coughing Forest", 2025),
        ("orbit", "Retour d'Orbite 9", "Back from Orbit 9", 2026),
        ("whale", "La Baleine de verre", "The Glass Whale", 2025),
        ("train", "Le Train de 23 h 58", "The 11:58 Train", 2026),
        ("cactus", "Cactus Motel", "Cactus Motel", 2024),
        ("suns", "Trois soleils pour Mona", "Three Suns for Mona", 2026),
        ("nap", "Le Voleur de sieste", "The Nap Thief", 2025),
        ("snow", "Les Cabanes du dernier hiver", "Cabins of the Last Winter", 2024)
    ];

    private static readonly (string Id, string French, string English)[] _genres =
    [
        ("16", "Animation", "Animation"), ("35", "Comédie", "Comedy"), ("14", "Fantastique", "Fantasy"),
        ("12", "Aventure", "Adventure"), ("878", "Science-Fiction", "Science Fiction"), ("9648", "Mystère", "Mystery"),
        ("10751", "Familial", "Family"), ("18", "Drame", "Drama")
    ];

    private static JsonNode Json(object value) => JsonSerializer.SerializeToNode(value, _json)!;

    private static string Id(int number) => $"f1c7d000-0000-4000-8000-{number:D12}";

    private static string Ago(double days) => DateTime.UtcNow.AddDays(-days).ToString("O");

    private static async Task PrepareChildrenAsync(IBrowserContext context, Fiction fiction)
    {
        static object Child(int number, string name) =>
            new { Id = $"0000000{number}-0000-4000-8000-000000000000", UserName = name, DisplayName = name, AvatarUrl = (string?)null, HasPin = false };
        await AnswerAsync(context, "**/api/users/me/managed-accounts",
            Json(new[] { Child(1, "Junior"), Child(5, fiction.IsFrench ? "Grande sœur" : "Big sister") }));
    }

    private static async Task PrepareDiscoverAsync(IBrowserContext context, Fiction fiction)
    {
        var isFrench = fiction.IsFrench;
        var items = _elsewhere.Select(title => new
        {
            MediaType = "Movie",
            ExternalId = $"k7-{title.Key}",
            Title = isFrench ? title.French : title.English,
            ReleaseYear = title.Year,
            PosterUrl = Fiction.Url($"discover-{title.Key}"),
            InWishes = title.Key == "orbit",
            RequestStatus = title.Key switch { "mushroom" => "Pending", "whale" => "Approved", _ => null },
            RequestAction = "Request"
        }).ToList();

        await AnswerAsync(context, "**/api/discovery/**", new JsonArray());
        await AnswerAsync(context, "**/api/discovery/preferences*", new JsonObject());
        await AnswerAsync(context, "**/api/discovery/availability*", Json(new
        {
            DiscoverEnabled = true,
            DiscoverAllowed = true,
            AllowedDiscoverKinds = new[] { "movie:discover" },
            DefaultDiscoverKinds = Array.Empty<string>(),
            Visibility = new { Hidden = false },
            RequestsEnabled = true,
            IssuesEnabled = false,
            MovieDiscoverEnabled = true,
            SerieDiscoverEnabled = true,
            MusicDiscoverEnabled = true,
            Quotas = Array.Empty<object>()
        }));
        await AnswerAsync(context, "**/api/discovery/**/rows*", Json(new object[]
        {
            new
            {
                Kind = "GenreShortcuts",
                Items = Array.Empty<object>(),
                Genres = _genres.Select(genre => new { genre.Id, Name = isFrench ? genre.French : genre.English })
            },
            new { Kind = "BecauseYouWatched", Subject = fiction.Name("pumpkin"), Items = items.Take(7), Genres = Array.Empty<object>() },
            new { Kind = "Trending", Items = items.Skip(7), Genres = Array.Empty<object>() }
        }));
    }

    private static async Task PrepareRequestsAsync(IBrowserContext context, Fiction fiction)
    {
        var isFrench = fiction.IsFrench;
        string In(string french, string english) => isFrench ? french : english;

        var soon = DateTime.UtcNow.AddMinutes(14.5).ToString("O");
        var progress = Json(new
        {
            State = "Downloading",
            Percent = 62,
            EstimatedCompletion = soon,
            Seasons = new object[]
            {
                new { SeasonNumber = 3, EpisodeCount = 10, EpisodeFileCount = 10, DownloadingCount = 0, State = "Imported" },
                new { SeasonNumber = 4, EpisodeCount = 8, EpisodeFileCount = 3, DownloadingCount = 3, State = "Downloading", Percent = 40, EstimatedCompletion = soon }
            }
        });

        JsonObject Asked(int number, string key, string status)
        {
            var title = _elsewhere.FirstOrDefault(t => t.Key == key);
            return Json(new
            {
                Id = Id(number),
                MediaType = "Movie",
                ExternalId = $"k7-{key}",
                Title = In(title.French, title.English),
                ReleaseYear = title.Year,
                PosterUrl = Fiction.Url($"discover-{key}"),
                Status = status,
                RequestedByUserId = Id(99),
                RequestedByName = "Alex",
                IsOwn = true,
                Created = Ago(number * 2),
                DestinationLibraryTitle = In("Films", "Movies"),
                QualityProfileName = "1080p"
            }).AsObject();
        }

        var serie = Json(new
        {
            Id = Id(1),
            MediaType = "Serie",
            ExternalId = "k7-polar",
            Title = fiction.Name("polar"),
            ReleaseYear = fiction.Year("polar"),
            PosterUrl = Fiction.Url("poster-polar"),
            Status = "Approved",
            RequestedByUserId = Id(99),
            RequestedByName = "Alex",
            IsOwn = true,
            Created = Ago(1),
            DecidedAt = Ago(1),
            DestinationLibraryTitle = In("Séries", "Series"),
            QualityProfileName = "1080p",
            Seasons = new[] { 3, 4 }
        }).AsObject();
        serie["progress"] = progress.DeepClone();
        var available = Asked(3, "whale", "Available");
        available["decidedAt"] = Ago(5);
        var searching = Asked(4, "orbit", "Approved");
        searching["decidedAt"] = Ago(7);
        searching["progress"] = Json(new { State = "Searching", Seasons = Array.Empty<object>() });
        var declined = Asked(5, "cactus", "Declined");
        declined["decidedAt"] = Ago(9);
        declined["declineReason"] = In("Déjà prévu pour le mois prochain", "Already planned for next month");

        var entries = new[] { serie, Asked(2, "mushroom", "Pending"), available, searching, declined }.Select(request => new JsonObject
        {
            ["key"] = $"request-{request["id"]}",
            ["kind"] = "Request",
            ["date"] = request["created"]!.DeepClone(),
            ["title"] = request["title"]!.DeepClone(),
            ["posterUrl"] = request["posterUrl"]!.DeepClone(),
            ["mediaType"] = request["mediaType"]!.DeepClone(),
            ["externalId"] = request["externalId"]!.DeepClone(),
            ["releaseYear"] = request["releaseYear"]!.DeepClone(),
            ["status"] = request["status"]!.DeepClone(),
            ["request"] = request.DeepClone()
        }).ToList();

        await context.RouteAsync("**/api/users/me/media-requests/page*", route =>
        {
            // Opening an entry asks for that one alone.
            var chosen = entries.Where(entry => route.Request.Url.Contains($"ey={entry["key"]}", StringComparison.Ordinal)).ToList();
            var items = chosen.Count > 0 ? chosen : entries;
            return route.JsonAsync(new JsonObject
            {
                ["items"] = new JsonArray([.. items.Select(entry => entry.DeepClone())]),
                ["totalCount"] = items.Count,
                ["requestsEnabled"] = true,
                ["issuesEnabled"] = true
            });
        });
        await AnswerAsync(context, "**/api/media-requests/*/progress", progress);
        await AnswerAsync(context, "**/api/discovery/titles/**", Json(new
        {
            MediaType = "Serie",
            ExternalId = "k7-polar",
            Title = fiction.Name("polar"),
            ReleaseYear = fiction.Year("polar"),
            PosterUrl = Fiction.Url("poster-polar"),
            BackdropUrl = Fiction.Url("back-polar"),
            Rating = 8.4,
            ContentRating = "12",
            Genres = fiction.Genres("polar"),
            Overview = fiction.Overview("polar"),
            CanRequest = true,
            RequestAction = "Request",
            QuotaRemaining = 6,
            CatalogMediaId = (string?)null,
            Seasons = new[] { (10, 10, "Present"), (8, 3, "Partial"), (10, 0, "Absent"), (8, 0, "Absent") }.Select((season, index) => new
            {
                Number = index + 1,
                Name = $"{In("Saison", "Season")} {index + 1}",
                EpisodeCount = season.Item1,
                AvailableEpisodeCount = season.Item2,
                State = season.Item3,
                Year = 2022 + index,
                PosterUrl = Fiction.Url($"season-{Math.Min(index + 1, 2)}")
            }),
            Destinations = new[] { new { LibraryId = Id(80), Title = In("Séries", "Series"), IsDefault = true } },
            RequestRights = new[] { "serie.whole", "serie.season", "serie.upcoming", "serie.watching" },
            Credits = Array.Empty<object>()
        }));
    }

    private static async Task PrepareStreamsAsync(IBrowserContext context, Fiction fiction)
    {
        // The hub would report that nobody is playing anything.
        await context.RouteAsync("**/negotiate*", route => route.AbortAsync());
        await AnswerAsync(context, "**/api/admin/streams", Json(new object[]
        {
            new
            {
                ConnectionId = "c1",
                UserId = Id(1),
                MediaId = Id(21),
                DeviceId = Id(41),
                State = 1,
                StartedAt = Ago(40 / 1440d),
                HasPlaybackProgress = true,
                UserName = "Alex",
                MediaTitle = fiction.Name("signal"),
                MediaType = "Movie",
                DeviceName = fiction.IsFrench ? "Télé du salon" : "Living room TV",
                DeviceClient = "Native",
                DeviceType = "TV",
                ThumbnailUrl = Fiction.Url("back-signal"),
                Position = 2520,
                Duration = 6740,
                StreamDecision = new
                {
                    Mode = "Direct",
                    Reason = 0,
                    SourceVideoCodec = "hevc",
                    SourceAudioCodec = "eac3",
                    StreamVideoCodec = "hevc",
                    StreamAudioCodec = "eac3",
                    SourceResolution = "2160p",
                    StreamResolution = "2160p",
                    Bitrate = 18000
                }
            },
            new
            {
                ConnectionId = "c2",
                UserId = Id(2),
                MediaId = Id(22),
                DeviceId = Id(42),
                State = 1,
                StartedAt = Ago(40 / 1440d),
                HasPlaybackProgress = true,
                UserName = "Camille",
                MediaTitle = fiction.Name("road"),
                MediaType = "Movie",
                DeviceName = "Firefox",
                DeviceClient = "Web",
                DeviceType = "Desktop",
                ThumbnailUrl = Fiction.Url("back-road"),
                Position = 4100,
                Duration = 6240,
                StreamDecision = new
                {
                    Mode = "Transcode",
                    Reason = "VideoCodecNotSupported",
                    SourceVideoCodec = "hevc",
                    SourceAudioCodec = "aac",
                    StreamVideoCodec = "h264",
                    StreamAudioCodec = "aac",
                    SourceResolution = "2160p",
                    StreamResolution = "1080p",
                    Bitrate = 8000,
                    IsHardwareAccelerated = true,
                    VideoEncoder = "h264_vaapi"
                }
            }
        }));
    }
}
