using System.Security.Cryptography;
using System.Text;

namespace CrestApps.OrchardCore.SiteBackups.Core.Encryption;

/// <summary>
/// One key backups are encrypted with. Every part gets a key of its own made from it.
/// </summary>
internal sealed class SiteBackupKey
{
    /// <summary>
    /// The bytes of a key.
    /// </summary>
    public const int Size = 32;

    /// <summary>
    /// The bytes of the identifier that tells keys apart.
    /// </summary>
    public const int IdSize = 8;

    private static readonly byte[] _idInfo = "CrestApps.SiteBackups.KeyId.v1"u8.ToArray();
    private static readonly byte[] _partInfo = "CrestApps.SiteBackups.Part.v1"u8.ToArray();
    private static readonly byte[] _nameInfo = "CrestApps.SiteBackups.Name.v1"u8.ToArray();

    private readonly byte[] _key;

    private SiteBackupKey(byte[] key)
    {
        _key = key;
        Id = HKDF.DeriveKey(HashAlgorithmName.SHA256, key, IdSize, info: _idInfo);
    }

    /// <summary>
    /// Gets the identifier, which says nothing about the key.
    /// </summary>
    public byte[] Id { get; }

    /// <summary>
    /// Reads a key.
    /// </summary>
    /// <param name="value">32 bytes as base64.</param>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> when it is one.</returns>
    public static bool TryParse(string value, out SiteBackupKey key)
    {
        key = null;

        var bytes = new byte[Size + 1];

        if (string.IsNullOrWhiteSpace(value) ||
            !Convert.TryFromBase64String(value.Trim(), bytes, out var length) ||
            length != Size ||
            bytes.AsSpan(0, Size).IndexOfAnyExcept(bytes[0]) < 0)
        {
            return false;
        }

        key = new SiteBackupKey(bytes[..Size]);

        return true;
    }

    /// <summary>
    /// Makes the key of one part.
    /// </summary>
    /// <param name="salt">The random salt of the part.</param>
    /// <returns>The key.</returns>
    public byte[] ForPart(ReadOnlySpan<byte> salt)
    {
        var key = new byte[Size];
        HKDF.DeriveKey(HashAlgorithmName.SHA256, _key, key, salt, _partInfo);

        return key;
    }

    /// <summary>
    /// Names content of a site. The same content has the same name in one site, and the name can't be worked out or
    /// compared between sites by someone who sees the store.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <param name="contentHash">The SHA-256 of the content, in hexadecimal.</param>
    /// <param name="isCompressed">Whether it is stored compressed, which makes it another part.</param>
    /// <returns>The name.</returns>
    public string NameContent(string siteId, string contentHash, bool isCompressed)
    {
        var key = HKDF.DeriveKey(HashAlgorithmName.SHA256, _key, Size, Encoding.UTF8.GetBytes(siteId), _nameInfo);

        return Convert.ToHexStringLower(HMACSHA256.HashData(key, Encoding.ASCII.GetBytes(isCompressed ? contentHash + ".gz" : contentHash)));
    }
}
