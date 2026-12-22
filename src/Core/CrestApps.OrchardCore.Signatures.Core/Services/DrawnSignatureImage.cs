using System.Buffers.Binary;
using System.IO.Compression;

namespace CrestApps.OrchardCore.Signatures.Core.Services;

/// <summary>
/// Checks a drawn signature: a PNG picture sent as a data URL by the shared signature pad, small enough to keep.
/// </summary>
public static class DrawnSignatureImage
{
    /// <summary>
    /// The start of a PNG data URL.
    /// </summary>
    public const string Prefix = "data:image/png;base64,";

    // Far more than the pad draws on the sharpest screen, and little enough to decode.
    private const long MaxPixels = 8_000_000;
    private const int HeaderLength = 33;
    private const int ChunkOverhead = 12;

    private static readonly byte[] _pngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>
    /// Gets whether a value is a PNG picture sent as a data URL, no longer than the given length.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="maxLength">The longest value kept.</param>
    /// <returns><see langword="true"/> when it is a PNG data URL.</returns>
    public static bool IsValid(string value, int maxLength = SignaturesConstants.MaxDrawnImageLength)
    {
        if (string.IsNullOrEmpty(value)
            || value.Length > maxLength
            || !value.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var data = value.AsSpan(Prefix.Length);
        var bytes = new byte[(data.Length * 3 / 4) + 3];

        return Convert.TryFromBase64Chars(data, bytes, out var written)
            && written > _pngSignature.Length
            && bytes.AsSpan(0, _pngSignature.Length).SequenceEqual(_pngSignature);
    }

    /// <summary>
    /// Reads the picture of a drawn signature to draw it in a document. Anyone with a link can send a picture, so it is
    /// only read when it is a plain PNG of a sensible size whose data unpacks to exactly that size: a small file that
    /// unpacks to gigabytes never reaches the code that decodes it.
    /// </summary>
    /// <param name="value">The drawing, as a PNG data URL.</param>
    /// <param name="image">The PNG file.</param>
    /// <returns><see langword="true"/> when the picture can be drawn.</returns>
    public static bool TryRead(string value, out byte[] image)
    {
        image = null;

        if (!IsValid(value))
        {
            return false;
        }

        var file = Convert.FromBase64String(value[Prefix.Length..]);

        if (file.Length < HeaderLength || !file.AsSpan(12, 4).SequenceEqual("IHDR"u8))
        {
            return false;
        }

        long width = BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(16, 4));
        long height = BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(20, 4));
        var channels = file[25] switch
        {
            0 or 3 => 1,
            2 => 3,
            4 => 2,
            6 => 4,
            _ => 0,
        };

        // Eight bits a channel and not interlaced, as a canvas writes it.
        if (width == 0 || height == 0 || width > MaxPixels || height > MaxPixels || width * height > MaxPixels || file[24] != 8 || channels == 0 || file[28] != 0)
        {
            return false;
        }

        // Each row starts with a byte that says how it is filtered.
        if (!UnpacksTo(file, height * ((width * channels) + 1)))
        {
            return false;
        }

        image = file;

        return true;
    }

    private static bool UnpacksTo(byte[] file, long length)
    {
        using var packed = new MemoryStream();

        for (var position = _pngSignature.Length; position + ChunkOverhead <= file.Length;)
        {
            var size = BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(position, 4));
            var type = file.AsSpan(position + 4, 4);

            if (size > file.Length - position - ChunkOverhead)
            {
                return false;
            }

            if (type.SequenceEqual("IDAT"u8))
            {
                packed.Write(file, position + 8, (int)size);
            }
            else if (type.SequenceEqual("IEND"u8))
            {
                break;
            }

            position += ChunkOverhead + (int)size;
        }

        packed.Position = 0;

        try
        {
            using var unpacked = new ZLibStream(packed, CompressionMode.Decompress);
            var buffer = new byte[81920];
            var total = 0L;

            for (var read = unpacked.Read(buffer); read > 0 && total <= length; read = unpacked.Read(buffer))
            {
                total += read;
            }

            return total == length;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }
}
