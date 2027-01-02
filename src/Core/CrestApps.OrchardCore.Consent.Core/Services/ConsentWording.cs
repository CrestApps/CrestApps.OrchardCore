using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Consent.Grants;

namespace CrestApps.OrchardCore.Consent.Core.Services;

/// <summary>
/// Proves that the wording of a consent is the one that was recorded.
/// </summary>
public static class ConsentWording
{
    /// <summary>
    /// Returns the SHA-256 of a text, in lower-case hexadecimal, or <see langword="null"/> for no text.
    /// </summary>
    /// <param name="text">The text.</param>
    public static string Hash(string text)
        => string.IsNullOrEmpty(text) ? null : Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    /// <summary>
    /// Returns whether a consent's wording is still the one that was recorded.
    /// </summary>
    /// <param name="grant">The consent.</param>
    public static bool IsIntact(ConsentGrant grant)
    {
        ArgumentNullException.ThrowIfNull(grant);

        return string.Equals(Hash(grant.Evidence?.Text), grant.WordingSha256, StringComparison.Ordinal);
    }
}
