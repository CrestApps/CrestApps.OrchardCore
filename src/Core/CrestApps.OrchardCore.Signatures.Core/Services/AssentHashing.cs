using System.Security.Cryptography;
using System.Text;

namespace CrestApps.OrchardCore.Signatures.Core.Services;

/// <summary>
/// Hashes the exact text a person signs, so the evidence proves which text it was.
/// </summary>
public static class AssentHashing
{
    /// <summary>
    /// Returns the SHA-256 of the UTF-8 bytes of a text, as lowercase hexadecimal. The text is hashed exactly as it is:
    /// no trimming, and no change to its line endings.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The hash, or <see langword="null"/> for a <see langword="null"/> text.</returns>
    public static string Sha256(string text)
        => text is null
            ? null
            : Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    /// <summary>
    /// Returns whether a text has the given SHA-256.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="sha256">The hash, as hexadecimal.</param>
    /// <returns><see langword="true"/> when the text hashes to it.</returns>
    public static bool Matches(string text, string sha256)
        => text is not null
            && !string.IsNullOrEmpty(sha256)
            && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Sha256(text)), Encoding.ASCII.GetBytes(sha256.ToLowerInvariant()));
}
