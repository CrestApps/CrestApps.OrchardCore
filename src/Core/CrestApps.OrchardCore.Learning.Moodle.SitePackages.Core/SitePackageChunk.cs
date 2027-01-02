using System.Buffers.Binary;

namespace CrestApps.OrchardCore.Learning.Moodle.SitePackages;

/// <summary>
/// The nonce and the authenticated data of a chunk. They tie it to its place, and say which one is the last of a volume,
/// so chunks can't be swapped, repeated or cut off.
/// </summary>
internal static class SitePackageChunk
{
    public const int NonceSize = 12;

    public static byte[] GetNonce(long index)
    {
        var nonce = new byte[NonceSize];
        BinaryPrimitives.WriteInt64BigEndian(nonce.AsSpan(4), index);

        return nonce;
    }

    public static byte[] GetAssociatedData(bool isLast)
        => [isLast ? (byte)1 : (byte)0];
}
