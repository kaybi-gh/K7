using System.Diagnostics;
using System.Net.Http.Json;
using System.Net.NetworkInformation;
using System.Text.Json;
using K7.Demo.Capture;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Requests;

namespace K7.Demo.Local;

/// <summary>
/// A throwaway K7 server filled with the demo media. The first run scans them and keeps a
/// snapshot (database, artwork, account); the next ones start from a copy of that snapshot.
/// </summary>
internal sealed class LocalServer : IAsyncDisposable
{
    private const int Port = 7791;

    private static readonly string _work = Path.Combine(RepoPaths.Tool, ".local");
    private static readonly string _build = Path.Combine(_work, "build");
    private static readonly string _snapshot = Path.Combine(_work, "snapshot");
    private static readonly string _run = Path.Combine(_work, "run");
    private static readonly string _logFile = Path.Combine(_work, "server.log");
    private static readonly string _webProject = Path.Combine(RepoPaths.Root, "src", "Server", "Web");

    private Process? _process;
    private StreamWriter? _log;

    private LocalServer(DemoAccount account)
    {
        Account = account;
    }

    public static Uri Url { get; } = new($"https://localhost:{Port}");

    /// <summary>The administrator the captures are taken with.</summary>
    public DemoAccount Account { get; }

    /// <summary>The account of a server already started by the server command.</summary>
    public static DemoAccount RunningAccount() =>
        IsRunning() ? ReadAccount(_run) : throw new DemoException($"No local demo server on port {Port}. Start it with the server command.");

    public static async Task<LocalServer> StartAsync(
        string mediaFolder, bool rebuildSnapshot, IReadOnlyList<string> hiddenSeries, CancellationToken cancellationToken = default)
    {
        if (IsRunning())
            throw new DemoException($"Port {Port} is taken: another local demo server may still be running.");

        await BuildAsync(cancellationToken);

        if (rebuildSnapshot || !Directory.Exists(_snapshot))
            await CreateSnapshotAsync(mediaFolder, cancellationToken);

        DeleteFolder(_run);
        CopyFolder(_snapshot, _run);
        var server = new LocalServer(ReadAccount(_run));
        try
        {
            await server.LaunchAsync(setupToken: null, cancellationToken);
            await DemoSeeder.SeedAsync(server.Account, hiddenSeries, cancellationToken);
            return server;
        }
        catch
        {
            await server.DisposeAsync();
            throw;
        }
    }

    public Task WaitForExitAsync(CancellationToken cancellationToken) => _process!.WaitForExitAsync(cancellationToken);

    public async ValueTask DisposeAsync()
    {
        if (_process is { } process)
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }

            process.Dispose();
            _process = null;
        }

        if (_log is not null)
            await _log.DisposeAsync();
        _log = null;
    }

    private static bool IsRunning() =>
        IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(e => e.Port == Port);

    private static async Task CreateSnapshotAsync(string mediaFolder, CancellationToken cancellationToken)
    {
        await DemoMedia.DownloadAsync(mediaFolder, cancellationToken);

        Console.WriteLine("SNAPSHOT first scan of the media");
        DeleteFolder(_run);
        Directory.CreateDirectory(_run);
        var account = new DemoAccount("Alex", DemoSeeder.NewPassword());
        await File.WriteAllTextAsync(AccountFile(_run), JsonSerializer.Serialize(account), cancellationToken);

        await using (var server = new LocalServer(account))
        {
            var setupToken = Guid.NewGuid().ToString("N");
            await server.LaunchAsync(setupToken, cancellationToken);

            using (var setup = DemoClient.CreateHttpClient(Url))
            {
                using var response = await setup.PostAsJsonAsync(
                    "api/setup/complete", new { account.Username, account.Password, setupToken }, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    var details = await response.Content.ReadAsStringAsync(cancellationToken);
                    throw new DemoException($"The setup answered {(int)response.StatusCode}: {details}");
                }
            }

            using var client = await DemoClient.SignInAsync(Url, account, cancellationToken);
            await client.Api.CreateLibraryAsync(Library("Movies", LibraryMediaType.Movie, "tmdb", mediaFolder), cancellationToken);
            await client.Api.CreateLibraryAsync(Library("Series", LibraryMediaType.Serie, "tmdb", mediaFolder), cancellationToken);
            await client.Api.CreateLibraryAsync(Library("Music", LibraryMediaType.Music, "musicbrainz", mediaFolder), cancellationToken);
            await WaitForTasksAsync(client, cancellationToken);
        }

        // The server is stopped: its database files no longer change.
        DeleteFolder(_snapshot);
        Directory.Move(_run, _snapshot);
    }

    private static CreateLibraryRequest Library(string title, LibraryMediaType type, string provider, string mediaFolder) => new()
    {
        Title = title,
        MediaType = type,
        RootPath = Path.Combine(mediaFolder, title.ToLowerInvariant()),
        MetadataProviderName = provider,
        MetadataLanguage = "en-US",
        MetadataFallbackLanguage = "en-US",
        // The snapshot must stay as it is, and the long analyses show on no capture.
        RealtimeMonitorEnabled = false,
        AutoScanIntervalHours = 0,
        IntroDetectionEnabled = false,
        ThemeSongGenerationEnabled = false,
        SeekbarThumbnailGenerationEnabled = false,
        MusicAudioAnalysisEnabled = false
    };

    /// <summary>A task can start others: the scan is over once nothing has been waiting for a while.</summary>
    private static async Task WaitForTasksAsync(DemoClient client, CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow.AddMinutes(45);
        var quietChecks = 0;
        var lastRemaining = -1;
        while (quietChecks < 6)
        {
            if (DateTime.UtcNow > deadline)
                throw new DemoException($"The scan did not finish in 45 minutes. See {_logFile}.");

            await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
            var summary = await client.Api.GetSummaryAsync(cancellationToken: cancellationToken);
            var remaining = summary.StatusCounts
                .Where(c => c.Status is BackgroundTaskStatus.Pending or BackgroundTaskStatus.InProgress or BackgroundTaskStatus.WaitingForRetry)
                .Sum(c => c.Count);
            quietChecks = remaining == 0 && summary.TotalCount > 0 ? quietChecks + 1 : 0;
            if (remaining != lastRemaining)
                Console.WriteLine($"  {remaining} tasks left of {summary.TotalCount}");
            lastRemaining = remaining;
        }
    }

    private static async Task BuildAsync(CancellationToken cancellationToken)
    {
        Console.WriteLine("BUILD server");
        // Its own output folder: a server running from the IDE locks the usual one.
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = _webProject,
            RedirectStandardOutput = true
        };
        foreach (var argument in new[] { "build", "-v", "q", "-nologo", "-tl:off", "--artifacts-path", _build })
            start.ArgumentList.Add(argument);

        using var build = Process.Start(start)!;
        var output = await build.StandardOutput.ReadToEndAsync(cancellationToken);
        await build.WaitForExitAsync(cancellationToken);
        if (build.ExitCode != 0)
            throw new DemoException($"The server does not build:\n{output}");
    }

    private async Task LaunchAsync(string? setupToken, CancellationToken cancellationToken)
    {
        var assembly = Path.Combine(_build, "bin", "K7.Server.Web", "debug", "K7.Server.Web.dll");
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = _webProject,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        // Everything the developer may have set for their own server is replaced here.
        var url = Url.ToString().TrimEnd('/');
        foreach (var argument in new[]
                 {
                     assembly,
                     "--environment=Development",
                     $"--contentRoot={_webProject}",
                     $"--urls={url}",
                     $"--BaseUrl={url}",
                     "--Server:Name=K7",
                     "--Database:Provider=Sqlite",
                     $"--Database:Name={Path.Combine(_run, "k7")}",
                     "--Authentication:Local:SignInEnabled=true",
                     "--Authentication:Oidc:Enabled=false",
                     $"--Security:ApiKeys:HashSecret={Guid.NewGuid():N}",
                     $"--Paths:Config={Path.Combine(_run, "config")}",
                     $"--Paths:Metadatas={Path.Combine(_run, "metadatas")}",
                     $"--Paths:Logs={Path.Combine(_run, "logs")}",
                     $"--Paths:Transcoding={Path.Combine(_run, "transcoding")}"
                 })
        {
            start.ArgumentList.Add(argument);
        }

        if (Environment.GetEnvironmentVariable("K7_FFMPEG_DIR") is { Length: > 0 } ffmpeg)
            start.ArgumentList.Add($"--Paths:FFMpegBinaryFolder={ffmpeg}");
        if (setupToken is not null)
            start.Environment["K7_SETUP_TOKEN"] = setupToken;

        Console.WriteLine($"SERVER {url} (log: {_logFile})");
        var log = TextWriter.Synchronized(_log = new StreamWriter(_logFile) { AutoFlush = true });
        _process = Process.Start(start)!;
        _process.OutputDataReceived += (_, line) => log.WriteLine(line.Data);
        _process.ErrorDataReceived += (_, line) => log.WriteLine(line.Data);
        _process.BeginOutputReadLine();
        _process.BeginErrorReadLine();

        using var client = DemoClient.CreateHttpClient(Url);
        var deadline = DateTime.UtcNow.AddMinutes(3);
        while (true)
        {
            if (_process.HasExited || DateTime.UtcNow > deadline)
                throw new DemoException($"The server did not start. See {_logFile}.");

            try
            {
                using var response = await client.GetAsync("api/setup/status", cancellationToken);
                if (response.IsSuccessStatusCode)
                    return;
            }
            catch (HttpRequestException)
            {
                // Not listening yet.
            }

            await Task.Delay(500, cancellationToken);
        }
    }

    private static string AccountFile(string folder) => Path.Combine(folder, "account.json");

    private static DemoAccount ReadAccount(string folder) =>
        JsonSerializer.Deserialize<DemoAccount>(File.ReadAllText(AccountFile(folder)))!;

    private static void DeleteFolder(string folder)
    {
        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
    }

    private static void CopyFolder(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var folder in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(target, Path.GetRelativePath(source, folder)));
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            File.Copy(file, Path.Combine(target, Path.GetRelativePath(source, file)));
    }
}
