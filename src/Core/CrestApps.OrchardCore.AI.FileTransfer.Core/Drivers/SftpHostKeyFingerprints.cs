namespace CrestApps.OrchardCore.AI.FileTransfer.Core.Drivers;

/// <summary>
/// Checks that a host key fingerprint is written in a form that <c>SftpHostKeys</c> of CrestApps.Core can match. Any other
/// text never matches a server's key, so the connection would always be refused.
/// </summary>
internal static class SftpHostKeyFingerprints
{
    private const string Sha256Prefix = "SHA256:";
    private const string Md5Prefix = "MD5:";
    private const int Sha256ByteCount = 32;
    private const int Sha256Base64Length = 43;
    private const int Md5HexLength = 32;

    private static readonly char[] _separators = [',', ';', ' ', '\t', '\r', '\n'];

    /// <summary>
    /// Determines whether every fingerprint of a value is one a server's key can match: the OpenSSH form (<c>SHA256:</c>
    /// and base64, with or without the padding), the base64 alone, or the older MD5 form in hexadecimal, with or without
    /// its colons and the <c>MD5:</c> prefix.
    /// </summary>
    /// <param name="value">One fingerprint, or several separated by commas, semicolons or whitespace.</param>
    /// <returns><see langword="true"/> when there is a fingerprint and all of them are valid.</returns>
    public static bool AreValid(string value)
    {
        var entries = value?.Split(_separators, StringSplitOptions.RemoveEmptyEntries) ?? [];

        return entries.Length > 0 && Array.TrueForAll(entries, IsValid);
    }

    private static bool IsValid(string entry)
    {
        if (entry.StartsWith(Sha256Prefix, StringComparison.OrdinalIgnoreCase))
        {
            return IsSha256(entry[Sha256Prefix.Length..]);
        }

        if (entry.StartsWith(Md5Prefix, StringComparison.OrdinalIgnoreCase))
        {
            return IsMd5(entry[Md5Prefix.Length..]);
        }

        return IsMd5(entry) || IsSha256(entry);
    }

    private static bool IsSha256(string value)
    {
        var base64 = value.TrimEnd('=');

        return base64.Length == Sha256Base64Length &&
            Convert.TryFromBase64String(base64 + "=", new byte[Sha256ByteCount], out var written) &&
            written == Sha256ByteCount;
    }

    private static bool IsMd5(string value)
    {
        var hex = value.Replace(":", string.Empty, StringComparison.Ordinal);

        return hex.Length == Md5HexLength && hex.All(char.IsAsciiHexDigit);
    }
}
