using System.Security.Cryptography;
using System.Text.Json;

namespace CrestApps.OrchardCore.Core.Services;

/// <summary>
/// Fingerprints content someone decides on, such as the offer of an estimate or the text of an article, so a decision
/// can be refused once the content changed. What the fingerprint covers is the caller's: it passes a projection.
/// </summary>
public static class JsonFingerprint
{
    /// <summary>
    /// Returns the SHA-256 of the content's JSON, as lowercase hexadecimal: the same content always gives the same
    /// fingerprint, and a change to it gives another. The order of properties counts, so a projection keeps its order.
    /// </summary>
    /// <param name="content">The content, an object that serializes to JSON.</param>
    /// <returns>The fingerprint, 64 characters.</returns>
    public static string Compute(object content)
    {
        ArgumentNullException.ThrowIfNull(content);

        return Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(content)));
    }
}
