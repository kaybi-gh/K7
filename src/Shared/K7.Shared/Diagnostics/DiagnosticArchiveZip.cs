using System.IO.Compression;
using System.Text;

namespace K7.Shared.Diagnostics;

public static class DiagnosticArchiveZip
{
    public static byte[] Create(IReadOnlyList<(string Path, string Content)> entries)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content) in entries)
                WriteEntry(zip, path, content);
        }

        return stream.ToArray();
    }

    public static byte[] Combine(byte[] clientZip, byte[] serverZip, string index)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(zip, "INDEX.txt", index);
            CopyEntries(zip, clientZip, "client/");
            CopyEntries(zip, serverZip, "server/");
        }

        return stream.ToArray();
    }

    private static void CopyEntries(ZipArchive target, byte[] sourceBytes, string prefix)
    {
        if (sourceBytes.Length == 0)
            return;

        using var sourceStream = new MemoryStream(sourceBytes);
        using var source = new ZipArchive(sourceStream, ZipArchiveMode.Read);
        foreach (var entry in source.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name))
                continue;

            var created = target.CreateEntry(prefix + entry.FullName.Replace('\\', '/'), CompressionLevel.Optimal);
            using var input = entry.Open();
            using var output = created.Open();
            input.CopyTo(output);
        }
    }

    private static void WriteEntry(ZipArchive zip, string path, string content)
    {
        var entry = zip.CreateEntry(path.Replace('\\', '/'), CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        writer.Write(content);
    }
}
