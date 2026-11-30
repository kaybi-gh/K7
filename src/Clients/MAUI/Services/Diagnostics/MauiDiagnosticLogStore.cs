namespace K7.Clients.MAUI.Services.Diagnostics;

public sealed class MauiClientLogStore : K7.Clients.Shared.Services.Diagnostics.IClientLogDurableStore
{
    private const int MaxBytes = 1_000_000;
    private readonly string _directory = Path.Combine(FileSystem.AppDataDirectory, "logs");
    private readonly object _gate = new();

    public void Append(string line)
    {
        lock (_gate)
        {
            Directory.CreateDirectory(_directory);
            var path = Path.Combine(_directory, "client.log");
            var info = new FileInfo(path);
            if (info.Exists && info.Length > MaxBytes)
            {
                var previous = Path.Combine(_directory, "client.1.log");
                if (File.Exists(previous))
                    File.Delete(previous);

                File.Move(path, previous);
            }

            File.AppendAllText(path, line + "\n");
        }
    }

    public Task<string> ReadAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            var previous = ReadTail(Path.Combine(_directory, "client.1.log"));
            var current = ReadTail(Path.Combine(_directory, "client.log"));
            var text = previous + current;
            if (text.Length > MaxBytes)
                text = text[^MaxBytes..];

            return Task.FromResult(text);
        }
    }

    private static string ReadTail(string path)
    {
        if (!File.Exists(path))
            return "";

        return File.ReadAllText(path);
    }
}

public sealed class MauiDiagnosticExtraLogs : K7.Clients.Shared.Services.Diagnostics.IDiagnosticExtraLogs
{
    public string? ReadAuthLog()
    {
        var temp = Path.Combine(Path.GetTempPath(), "k7-auth.log");
        var app = Path.Combine(FileSystem.AppDataDirectory, "k7-auth.log");
        return Tail(File.Exists(app) ? app : temp);
    }

    public string? ReadJsExceptionsLog() =>
        Tail(Path.Combine(FileSystem.AppDataDirectory, "k7-js-exceptions.log"));

    private static string? Tail(string path)
    {
        if (!File.Exists(path))
            return null;

        var text = File.ReadAllText(path);
        if (text.Length > 256_000)
            text = text[^256_000..];

        return text;
    }
}

public sealed class MauiDiagnosticReportSaver : K7.Clients.Shared.Services.Diagnostics.IDiagnosticReportSaver
{
    public async Task SaveAsync(byte[] bytes, string fileName, CancellationToken cancellationToken = default)
    {
        var path = Path.Combine(FileSystem.CacheDirectory, fileName);
        await File.WriteAllBytesAsync(path, bytes, cancellationToken);
        await Share.RequestAsync(new ShareFileRequest(fileName, new ShareFile(path)));
    }
}
