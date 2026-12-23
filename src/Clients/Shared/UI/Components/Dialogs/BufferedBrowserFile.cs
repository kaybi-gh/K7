using Microsoft.AspNetCore.Components.Forms;

namespace K7.Clients.Shared.UI.Components.Dialogs;

/// <summary>A picked file kept in memory, readable after the input it came from has left the page.</summary>
internal sealed class BufferedBrowserFile : IBrowserFile
{
    private readonly byte[] _content;

    private BufferedBrowserFile(IBrowserFile source, byte[] content)
    {
        _content = content;
        Name = source.Name;
        LastModified = source.LastModified;
        ContentType = source.ContentType;
    }

    public string Name { get; }

    public DateTimeOffset LastModified { get; }

    public long Size => _content.Length;

    public string ContentType { get; }

    public static async Task<BufferedBrowserFile> ReadAsync(
        IBrowserFile source,
        long maxAllowedSize,
        CancellationToken cancellationToken = default)
    {
        await using var stream = source.OpenReadStream(maxAllowedSize, cancellationToken);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken);
        return new BufferedBrowserFile(source, buffer.ToArray());
    }

    public Stream OpenReadStream(long maxAllowedSize = 512000, CancellationToken cancellationToken = default) =>
        Size > maxAllowedSize
            ? throw new IOException($"The file is larger than {maxAllowedSize} bytes.")
            : new MemoryStream(_content, writable: false);
}
