using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace K7.Demo.Site;

/// <summary>
/// Swaps every media the app asks for with the made-up library of the site. Only in the browser
/// that takes the captures: the server is not touched. The drawings are in fiction/pictures.
/// </summary>
internal sealed partial class Fiction
{
    public const string MoviesGroup = "f1c7a000-0000-4000-8000-000000000001";
    public const string SeriesGroup = "f1c7a000-0000-4000-8000-000000000002";
    public const string MusicGroup = "f1c7a000-0000-4000-8000-000000000003";

    private const string PicturePrefix = "f1c71000-0000-4000-8000-";

    private static readonly string[] _pictures = [.. Directory
        .EnumerateFiles(Path.Combine(RepoPaths.Tool, "fiction", "pictures"), "*.svg")
        .Select(file => LanguageSuffix().Replace(Path.GetFileNameWithoutExtension(file), ""))
        .Distinct()
        .Order(StringComparer.Ordinal)];

    private static readonly string[] _movies =
        ["signal", "road", "fifth", "hotel", "pumpkin", "robot", "cat", "penguin", "dragon"];
    private static readonly string[] _series = ["polar", "tea", "lost"];
    private static readonly string[] _albums = ["waves", "jazz", "pop", "grid", "leaf"];
    private static readonly string[] _mixed =
        ["polar", "signal", "road", "tea", "fifth", "penguin", "hotel", "lost", "robot"];
    private static readonly string[] _similar =
        ["hotel", "road", "fifth", "pumpkin", "polar", "tea", "robot", "lost"];

    private static readonly Dictionary<string, Title> _titles = new()
    {
        ["signal"] = new("Le Signal de 3 h 12", "The 3:12 Signal", 2025, "16,42,56"),
        ["road"] = new("Kilomètre zéro", "Kilometre Zero", 2024, "107,47,64"),
        ["fifth"] = new("Le Voisin du cinquième", "The Neighbor Upstairs", 2023, "69,77,125"),
        ["hotel"] = new("Hôtel du dernier étage", "Top Floor Hotel", 2022, "109,31,34"),
        ["pumpkin"] = new("La Nuit des citrouilles", "Pumpkin Night", 2024, "60,40,80"),
        ["robot"] = new("L'Île aux robots", "Robot Island", 2023, "190,90,60"),
        ["cat"] = new("Le Chat du grenier", "The Attic Cat", 2023, "90,47,76"),
        ["penguin"] = new("Capitaine Pingouin", "Captain Penguin", 2024, "80,130,130"),
        ["dragon"] = new("Le Goûter des dragons", "Dragon Teatime", 2025, "150,110,60"),
        ["polar"] = new("Station Boréale", "Station Borealis", 2024, "16,40,74", Count: 18),
        ["tea"] = new("Meurtre au salon de thé", "Murder at the Tea Room", 2023, "36,80,76", Count: 12),
        ["lost"] = new("Le Bureau des objets perdus", "The Lost and Found", 2025, "138,79,40", Count: 8),
        ["waves"] = new("Fréquence libre", "Open Frequency", 2025, "224,112,66", Count: 11, Artist: "Les Ondes Courtes"),
        ["jazz"] = new("Minuit moins le quart", "Quarter to Midnight", 2021, "196,120,60", Count: 11, Artist: "Trio Belvédère"),
        ["pop"] = new("Soleil de poche", "Pocket Sun", 2024, "239,111,97", Count: 11, Artist: "Lune Corail"),
        ["grid"] = new("Autoroute 88", "Highway 88", 2022, "255,94,122", Count: 11, Artist: "Zéphyr 88"),
        ["leaf"] = new("Racines", "Roots", 2023, "196,112,58", Count: 11, Artist: "Ama Solène")
    };

    // The three titles that open a home, with all their details.
    private static readonly Dictionary<string, Sheet> _sheets = new()
    {
        ["signal"] = new(8.1, 112, "12", ["Thriller", "Mystère"], ["Thriller", "Mystery"],
            "Seul dans une station radio au bord d'une falaise, un opérateur de nuit reçoit chaque soir le même appel de détresse, à 3 h 12 précises. Le navire qui l'envoie a coulé il y a quarante ans. Quand la voix à l'autre bout prononce son nom, il décide de lui répondre.",
            "Alone in a radio station on the edge of a cliff, a night operator picks up the same distress call every night, at exactly 3:12. The ship sending it sank forty years ago. When the voice on the other end says his name, he decides to answer."),
        ["road"] = new(7.8, 104, "10", ["Drame", "Road movie"], ["Drama", "Road movie"],
            "Deux sœurs qui ne se parlent plus héritent d'une vieille voiture et d'une carte routière annotée par leur père. Elles ont trois jours pour rejoindre le point de départ.",
            "Two sisters who no longer speak inherit an old car and a road map annotated by their father. They have three days to get back to where it all started."),
        ["polar"] = new(8.4, 52, "12", ["Science-fiction", "Mystère"], ["Science fiction", "Mystery"],
            "Dans une base polaire coupée du monde pour l'hiver, une équipe de six personnes compte soudain sept membres. Personne ne se souvient de qui est arrivé en dernier.",
            "In a polar base cut off for the winter, a crew of six suddenly counts seven members. Nobody remembers who came last.")
    };

    private static readonly (string Name, string French, string English)[] _cast =
    [
        ("Tomas Kerguel", "L'opérateur", "The operator"), ("Ilona Brezac", "La gardienne", "The keeper"),
        ("Anouk Delmare", "L'enquêtrice", "The investigator"), ("Joris Vasseray", "Le capitaine", "The captain"),
        ("Judith Orsel", "La sœur", "The sister"), ("Samir Haddoune", "Le mécanicien", "The engineer"),
        ("Maud Tesseire", "La voix", "The voice")
    ];

    private static readonly (string French, string English)[] _songs =
    [
        ("Grandes ondes", "Long Waves"), ("Brouillage", "Static"), ("Station fantôme", "Ghost Station"),
        ("Marée basse", "Low Tide"), ("Fréquence libre", "Open Frequency"), ("Antenne", "Antenna"),
        ("Nuit claire", "Clear Night")
    ];

    private readonly string _language;

    public Fiction(string language)
    {
        _language = language;
    }

    public bool IsFrench => _language == "fr";

    public static string PictureId(string name)
    {
        var index = Array.IndexOf(_pictures, name);
        return index >= 0 ? $"{PicturePrefix}{index:D12}" : throw new DemoException($"No picture named {name} in fiction/pictures.");
    }

    public string Name(string key) => In(_titles[key].French, _titles[key].English);

    public int Year(string key) => _titles[key].Year;

    public string Overview(string key) => In(_sheets[key].FrenchText, _sheets[key].EnglishText);

    public string[] Genres(string key) => IsFrench ? _sheets[key].FrenchGenres : _sheets[key].EnglishGenres;

    /// <summary>Text of a drawing: its version in this language when it holds words.</summary>
    public string Svg(string name)
    {
        var folder = Path.Combine(RepoPaths.Tool, "fiction", "pictures");
        var translated = Path.Combine(folder, $"{name}-{_language}.svg");
        return File.ReadAllText(File.Exists(translated) ? translated : Path.Combine(folder, $"{name}.svg"));
    }

    /// <summary>Address of a drawing for the data that takes a plain URL. Served by <see cref="ServeDrawingsAsync"/>.</summary>
    public static string Url(string name) => $"{Local.LocalServer.Url}k7-art/{name}.svg";

    public Task ServeDrawingsAsync(IBrowserContext context) =>
        context.RouteAsync("**/k7-art/**", route => FulfillSvgAsync(route, Svg(Path.GetFileNameWithoutExtension(new Uri(route.Request.Url).AbsolutePath))));

    public async Task InstallAsync(IBrowserContext context)
    {
        await context.RouteAsync($"**/api/metadata-pictures/{PicturePrefix}*", route =>
        {
            var id = new Uri(route.Request.Url).Segments[^1];
            return FulfillSvgAsync(route, Svg(_pictures[int.Parse(id.Split('-')[^1])]));
        });
        await context.RouteAsync("**/api/home/feed*", route =>
        {
            var url = route.Request.Url;
            var keys = url.Contains(MoviesGroup) ? _movies : url.Contains(SeriesGroup) ? _series : url.Contains(MusicGroup) ? _albums : _mixed;
            return route.JsonAsync(new JsonObject
            {
                ["items"] = JsonItems(keys.Select(Card)),
                ["pageNumber"] = 1,
                ["totalPages"] = 1,
                ["totalCount"] = keys.Length,
                ["hasPreviousPage"] = false,
                ["hasNextPage"] = false
            });
        });
        await context.RouteAsync("**/api/library-groups", route => route.EditAsync(groups =>
        {
            foreach (var group in groups.AsArray().OfType<JsonObject>())
            {
                var (key, picture, title) = (string?)group["mediaType"] switch
                {
                    "Movie" => ("signal", "back-signal", In("Films", "Movies")),
                    "Serie" => ("polar", "back-polar", In("Séries", "Series")),
                    _ => ("waves", "cover-waves", In("Musique", "Music"))
                };
                group["title"] = title;
                group["coverPictureId"] = PictureId(picture);
                group["coverDominantColor"] = _titles[key].Color;
            }
        }));
        await context.RouteAsync("**/api/medias/*/suggestions*", route => route.EditAsync(suggestions =>
        {
            foreach (var (name, value) in suggestions.AsObject().ToList())
            {
                if (value is JsonArray)
                    suggestions[name] = new JsonArray();
            }

            suggestions["similar"] = JsonItems(_similar.Select(key => new JsonObject
            {
                ["$type"] = TypeOf(key),
                ["id"] = MediaId(key),
                ["title"] = Name(key),
                ["sortTitle"] = Name(key),
                ["releaseDate"] = $"{Year(key)}-02-01",
                ["created"] = "2026-08-03T20:28:17Z",
                ["pictures"] = Pictures(key)
            }));
        }));
        // The seeded reviews are about the real films.
        await context.RouteAsync("**/api/medias/*/reviews", route => route.JsonAsync(new JsonArray()));
        await context.RouteAsync(MediaAddress(), route => route.Request.Method == "GET" ? route.EditAsync(Rewrite) : route.AbortAsync());
    }

    private static Task FulfillSvgAsync(IRoute route, string svg) => route.FulfillAsync(new()
    {
        ContentType = "image/svg+xml",
        Headers = new Dictionary<string, string> { ["access-control-allow-origin"] = "*" },
        Body = svg
    });

    private static string TypeOf(string key) =>
        _albums.Contains(key) ? "MusicAlbum" : _series.Contains(key) ? "Serie" : "Movie";

    private static string MediaId(string key) =>
        $"f1c7{_titles.Keys.ToList().IndexOf(key):D4}-aaaa-4000-8000-000000000001";

    private static JsonObject Picture(string name, string type, int width, int height, string color, params string[] sizes) => new()
    {
        ["id"] = PictureId(name),
        ["type"] = type,
        ["uri"] = $"/api/metadata-pictures/{PictureId(name)}",
        ["originalWidth"] = width,
        ["originalHeight"] = height,
        ["dominantColor"] = color,
        ["availableSizes"] = JsonItems(sizes.Select(size => JsonValue.Create(size)))
    };

    private static JsonArray Pictures(string key)
    {
        var color = _titles[key].Color;
        if (_albums.Contains(key))
            return [Picture($"cover-{key}", "Cover", 900, 900, color, "Small", "Medium")];

        JsonArray pictures =
        [
            Picture($"poster-{key}", "Poster", 800, 1200, color, "Small", "Medium"),
            Picture($"back-{key}", "Backdrop", 1920, 1080, color)
        ];
        if (_pictures.Contains($"logo-{key}"))
            pictures.Add((JsonNode)Picture($"logo-{key}", "Logo", 430, 170, color, "Medium"));
        return pictures;
    }

    private static JsonArray JsonItems(IEnumerable<JsonNode?> items) => new([.. items]);

    /// <summary>
    /// The local server does not analyze the music: a quiet start, two rises and a fade out,
    /// always the same for a track.
    /// </summary>
    private static JsonArray Waveform(int track)
    {
        var random = new Random(track);
        return JsonItems(Enumerable.Range(0, 200).Select(i =>
        {
            var x = i / 199d;
            var body = Math.Min(1, x * 9) * Math.Min(1, (1 - x) * 7);
            var swell = 0.5 + 0.28 * Math.Sin(x * 9.5 - 1) + 0.14 * Math.Sin(x * 31 + track);
            return JsonValue.Create(Math.Round(Math.Clamp(body * swell * (0.6 + random.NextDouble() * 0.65), 0.05, 1), 3));
        }));
    }

    [GeneratedRegex("-(fr|en)$")]
    private static partial Regex LanguageSuffix();

    [GeneratedRegex(@"/api/medias/[0-9a-f-]{36}(\?.*)?$")]
    private static partial Regex MediaAddress();

    private string In(string french, string english) => IsFrench ? french : english;

    private JsonObject Card(string key)
    {
        var title = _titles[key];
        var type = TypeOf(key);
        var route = type switch { "MusicAlbum" => "/music/albums/", "Serie" => "/series/", _ => "/movies/" };
        var card = new JsonObject
        {
            ["id"] = MediaId(key),
            ["title"] = Name(key),
            ["mediaType"] = type,
            ["pictures"] = Pictures(key),
            ["groupCount"] = title.Count,
            ["releaseDate"] = $"{title.Year}-03-01",
            ["watched"] = false,
            ["progress"] = 0,
            ["navigationTarget"] = route + MediaId(key)
        };
        if (title.Artist is not null)
            card["additionalInfo"] = title.Artist;
        if (_sheets.TryGetValue(key, out var sheet))
        {
            card["overview"] = Overview(key);
            card["genres"] = JsonItems(Genres(key).Select(genre => JsonValue.Create(genre)));
            card["contentRating"] = sheet.ContentRating;
            card["runtimeMinutes"] = sheet.Minutes;
            card["rating"] = sheet.Rating;
        }

        return card;
    }

    private void Rewrite(JsonNode node)
    {
        var media = node.AsObject();
        switch ((string?)media["$type"])
        {
            case "MusicArtist":
                break;
            case "MusicAlbum":
                RewriteAlbum(media);
                break;
            case { } type when type.StartsWith("Music", StringComparison.Ordinal):
                RewriteTrack(media);
                break;
            case "Serie":
                RewriteVideo(media, "polar", [2, 5, 1, 3, 4, 0, 6]);
                RewriteSeasons(media);
                break;
            case "Movie":
                RewriteVideo(media, "signal", [0, 1, 2, 3, 4, 5, 6]);
                // Another picture may just have played the film: the button must still say Play.
                media["userState"] = null;
                if (media["indexedFiles"]?[0] is JsonObject file && file["fileMetadata"] is JsonObject metadata)
                {
                    file["name"] = Name("signal");
                    metadata["duration"] = "01:52:20";
                    metadata["videoResolution"] = "_1080p";
                }

                break;
        }
    }

    private void RewriteVideo(JsonObject media, string key, int[] cast)
    {
        var sheet = _sheets[key];
        var mediaId = (string?)media["id"];
        media["title"] = Name(key);
        media["sortTitle"] = Name(key);
        media["originalTitle"] = Name(key);
        media["tagLine"] = "";
        media["releaseDate"] = $"{Year(key)}-10-03";
        media["contentRating"] = sheet.ContentRating;
        media["studios"] = new JsonArray(In("Studio Falaise", "Cliff Pictures"));
        media["genres"] = JsonItems(Genres(key).Select(genre => JsonValue.Create(genre)));
        media["overview"] = Overview(key);
        media["pictures"] = Pictures(key);
        if (media["ratings"] is JsonArray { Count: > 0 } ratings)
            ratings[0]!["value"] = sheet.Rating;
        media["personRoles"] = JsonItems(cast.Select((person, order) => new JsonObject
        {
            ["$type"] = "Actor",
            ["characterName"] = In(_cast[person].French, _cast[person].English),
            ["id"] = $"f1c75000-0000-4000-8000-{person:D12}",
            ["mediaId"] = mediaId,
            ["order"] = order,
            ["person"] = new JsonObject
            {
                ["id"] = $"f1c76000-0000-4000-8000-{person:D12}",
                ["name"] = _cast[person].Name,
                ["gender"] = "NotSpecified",
                ["portraitPicture"] = Picture($"face-{person}", "Portrait", 400, 400, "23,64,79")
            },
            ["externalIds"] = new JsonArray()
        }));
    }

    private void RewriteSeasons(JsonObject serie)
    {
        serie["hasThemeSong"] = false;
        serie["status"] = In("En cours", "Continuing");
        if (serie["seasons"] is not JsonArray { Count: > 0 } seasons)
            return;

        serie["seasons"] = JsonItems(new[] { (Number: 1, Episodes: 10), (Number: 2, Episodes: 8) }.Select(season =>
        {
            var copy = seasons[0]!.DeepClone().AsObject();
            JsonObject Poster() => Picture($"season-{season.Number}", "Poster", 800, 1200, _titles["polar"].Color, "Small", "Medium");
            if (season.Number > 1)
                copy["id"] = MediaId("lost");
            copy["seasonNumber"] = season.Number;
            copy["title"] = $"{In("Saison", "Season")} {season.Number}";
            copy["serieTitle"] = Name("polar");
            copy["episodeCount"] = season.Episodes;
            copy["poster"] = Poster();
            copy["seriePictures"] = Pictures("polar");
            copy["pictures"] = new JsonArray(Poster());
            return copy;
        }));
    }

    private void RewriteAlbum(JsonObject album)
    {
        album["title"] = Name("waves");
        album["sortTitle"] = Name("waves");
        album["artistName"] = _titles["waves"].Artist;
        album["releaseDate"] = $"{Year("waves")}-01-01";
        album["pictures"] = Pictures("waves");
        foreach (var track in album["tracks"]?.AsArray().OfType<JsonObject>() ?? [])
            RewriteTrack(track);
    }

    private void RewriteTrack(JsonObject track)
    {
        var number = (int?)track["trackNumber"] ?? 1;
        var (french, english) = _songs[(number - 1) % _songs.Length];
        track["title"] = In(french, english);
        track["sortTitle"] = In(french, english);
        track["albumTitle"] = Name("waves");
        track["artistName"] = _titles["waves"].Artist;
        track["releaseDate"] = $"{Year("waves")}-01-01";
        track["pictures"] = Pictures("waves");
        track["artistCredits"] = new JsonArray(new JsonObject
        {
            ["artistId"] = track["artistId"]?.DeepClone(),
            ["artistName"] = _titles["waves"].Artist,
            ["isGuest"] = false
        });
        if (track["waveformPeaks"] is not JsonArray { Count: > 0 })
            track["waveformPeaks"] = Waveform(number);
    }

    private sealed record Title(string French, string English, int Year, string Color, int Count = 1, string? Artist = null);

    private sealed record Sheet(
        double Rating, int Minutes, string ContentRating, string[] FrenchGenres, string[] EnglishGenres, string FrenchText, string EnglishText);
}
