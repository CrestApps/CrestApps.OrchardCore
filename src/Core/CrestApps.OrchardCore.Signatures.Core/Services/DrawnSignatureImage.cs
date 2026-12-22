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
}
