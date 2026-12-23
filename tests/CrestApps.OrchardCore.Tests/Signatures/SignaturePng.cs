using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using CrestApps.OrchardCore.Signatures.Core.Services;

namespace CrestApps.OrchardCore.Tests.Signatures;

/// <summary>
/// Writes the PNG a signature pad sends: dark ink on a see-through background.
/// </summary>
internal static class SignaturePng
{
    /// <summary>
    /// Writes a picture with a dark line across its middle.
    /// </summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="extraBytes">How many bytes the picture's data holds beyond its size.</param>
    public static byte[] Create(int width = 60, int height = 20, int extraBytes = 0)
    {
        var rows = new byte[(height * ((width * 4) + 1)) + extraBytes];

        for (var x = 0; x < width; x++)
        {
            var pixel = (height / 2 * ((width * 4) + 1)) + 1 + (x * 4);
            rows[pixel] = 33;
            rows[pixel + 1] = 37;
            rows[pixel + 2] = 41;
            rows[pixel + 3] = 255;
        }

        using var packed = new MemoryStream();

        using (var zip = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zip.Write(rows);
        }

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;
        header[9] = 6;

        using var file = new MemoryStream();
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        WriteChunk(file, "IHDR", header);
        WriteChunk(file, "IDAT", packed.ToArray());
        WriteChunk(file, "IEND", []);

        return file.ToArray();
    }

    /// <summary>
    /// Gets a PNG as the data URL the pad posts.
    /// </summary>
    /// <param name="png">The PNG.</param>
    public static string ToDataUrl(byte[] png)
        => DrawnSignatureImage.Prefix + Convert.ToBase64String(png);

    private static void WriteChunk(MemoryStream file, string type, byte[] data)
    {
        byte[] content = [.. Encoding.ASCII.GetBytes(type), .. data];
        var number = new byte[4];

        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        file.Write(number);
        file.Write(content);
        BinaryPrimitives.WriteUInt32BigEndian(number, Checksum(content));
        file.Write(number);
    }

    private static uint Checksum(byte[] content)
    {
        var checksum = uint.MaxValue;

        foreach (var value in content)
        {
            checksum ^= value;

            for (var bit = 0; bit < 8; bit++)
            {
                checksum = (checksum >> 1) ^ (0xEDB88320u * (checksum & 1));
            }
        }

        return ~checksum;
    }
}
