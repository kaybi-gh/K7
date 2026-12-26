using System.Net;
using System.Text.Json;

namespace K7.Demo.Local;

/// <summary>Downloads the free films, series and albums of demo-media.json.</summary>
internal static class DemoMedia
{
    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);

    public static string DefaultFolder { get; } = Path.Combine(RepoPaths.Tool, "demo-media");

    /// <summary>Files already there are kept: a stopped download goes on where it was.</summary>
    public static async Task DownloadAsync(string folder, CancellationToken cancellationToken = default)
    {
        var list = await File.ReadAllTextAsync(Path.Combine(RepoPaths.Tool, "demo-media.json"), cancellationToken);
        var missing = JsonSerializer.Deserialize<List<MediaFile>>(list, _jsonOptions)!
            .Where(file => !File.Exists(Path.Combine(folder, file.Path)))
            .ToList();
        if (missing.Count == 0)
            return;

        Console.WriteLine($"MEDIA {missing.Count} files to download to {folder}");
        using var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("k7-demo/1.0");

        var options = new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = cancellationToken };
        await Parallel.ForEachAsync(missing, options, async (file, token) =>
        {
            await DownloadAsync(client, file, Path.Combine(folder, file.Path), token);
            Console.WriteLine($"  {file.Path}");
        });
    }

    private static async Task DownloadAsync(HttpClient client, MediaFile file, string target, CancellationToken cancellationToken)
    {
        const int attempts = 5;
        var partial = target + ".part";
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);

        for (var attempt = 1; ; attempt++)
        {
            var delay = TimeSpan.FromSeconds(5 * attempt);
            try
            {
                using var response = await client.GetAsync(file.Url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                if (response.StatusCode is HttpStatusCode.TooManyRequests)
                    delay = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(30);
                response.EnsureSuccessStatusCode();
                await using (var output = File.Create(partial))
                    await response.Content.CopyToAsync(output, cancellationToken);

                File.Move(partial, target);
                return;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException)
            {
                if (attempt == attempts)
                    throw new DemoException($"Could not download {file.Url}: {ex.Message}");

                await Task.Delay(delay, cancellationToken);
            }
        }
    }

    private sealed record MediaFile(string Path, string Url);
}
