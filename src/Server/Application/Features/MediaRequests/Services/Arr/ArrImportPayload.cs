using System.Text.Json;

namespace K7.Server.Application.Features.MediaRequests.Services.Arr;

public static class ArrImportPayload
{
    private const string ImportEvent = "Download";

    /// <summary>
    /// Paths of the files a Radarr, Sonarr or Lidarr import webhook reports. Radarr sends
    /// <c>movieFile.path</c>; Sonarr sends <c>episodeFile.path</c> or, for several episodes,
    /// <c>episodeFiles[].path</c>; Lidarr sends <c>trackFiles[].path</c>. Without a file path
    /// the folder of the title is used.
    /// </summary>
    public static IReadOnlyList<string> ReadImportedPaths(JsonElement body)
    {
        if (body.ValueKind != JsonValueKind.Object
            || !string.Equals(ReadString(body, "eventType"), ImportEvent, StringComparison.OrdinalIgnoreCase))
            return [];

        var paths = new List<string>();
        Add(paths, ReadString(body, "movieFile", "path"));
        Add(paths, ReadString(body, "episodeFile", "path"));

        foreach (var list in new[] { "episodeFiles", "trackFiles" })
        {
            if (body.TryGetProperty(list, out var files) && files.ValueKind == JsonValueKind.Array)
            {
                foreach (var file in files.EnumerateArray())
                    Add(paths, ReadString(file, "path"));
            }
        }

        if (paths.Count == 0)
        {
            Add(paths, ReadString(body, "movie", "folderPath"));
            Add(paths, ReadString(body, "series", "path"));
            Add(paths, ReadString(body, "artist", "path"));
        }

        return paths.Distinct(StringComparer.Ordinal).ToList();
    }

    private static void Add(List<string> paths, string? path)
    {
        if (!string.IsNullOrWhiteSpace(path))
            paths.Add(path);
    }

    private static string? ReadString(JsonElement element, params string[] propertyPath)
    {
        var current = element;
        foreach (var name in propertyPath)
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(name, out current))
                return null;
        }

        return current.ValueKind == JsonValueKind.String ? current.GetString() : null;
    }
}
