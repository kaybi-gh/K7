using System.Buffers.Binary;
using System.IO.Compression;

namespace K7.Demo.Capture;

internal readonly record struct PngInfo(int Width, int Height, byte ColorType);

/// <summary>
/// Writes a PNG with or without an alpha channel: Google Play takes one or the other
/// depending on the image, and the browser always writes one.
/// </summary>
internal static class Png
{
    public const byte Rgb = 2;
    public const byte Rgba = 6;

    private static ReadOnlySpan<byte> Signature => [137, 80, 78, 71, 13, 10, 26, 10];

    public static PngInfo Read(string path)
    {
        Span<byte> header = stackalloc byte[26];
        using var file = File.OpenRead(path);
        file.ReadExactly(header);
        return new PngInfo(
            BinaryPrimitives.ReadInt32BigEndian(header[16..]),
            BinaryPrimitives.ReadInt32BigEndian(header[20..]),
            header[25]);
    }

    public static void Write(string path, int width, int height, ReadOnlySpan<byte> rgba, byte colorType)
    {
        var channels = colorType == Rgba ? 4 : 3;
        var rows = new byte[(width * channels + 1) * height];
        var target = 0;
        for (var y = 0; y < height; y++)
        {
            target++;
            for (var x = 0; x < width; x++)
            {
                rgba.Slice((y * width + x) * 4, channels).CopyTo(rows.AsSpan(target));
                target += channels;
            }
        }

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(rows);

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;
        header[9] = colorType;

        using var file = File.Create(path);
        file.Write(Signature);
        WriteChunk(file, "IHDR"u8, header);
        WriteChunk(file, "IDAT"u8, compressed.ToArray());
        WriteChunk(file, "IEND"u8, []);
    }

    private static void WriteChunk(Stream stream, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        stream.Write(number);
        stream.Write(type);
        stream.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(number, ~Crc(Crc(uint.MaxValue, type), data));
        stream.Write(number);
    }

    private static uint Crc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (var value in data)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
                crc = (crc >> 1) ^ (0xedb88320 & (uint)-(int)(crc & 1));
        }

        return crc;
    }
}
