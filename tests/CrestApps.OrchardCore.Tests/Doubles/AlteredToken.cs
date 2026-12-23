namespace CrestApps.OrchardCore.Tests.Doubles;

/// <summary>
/// Alters a protected token, for tests that a changed token opens nothing.
/// </summary>
internal static class AlteredToken
{
    /// <summary>
    /// Replaces the character in the middle of a token with another one. The last characters are no place for it: they
    /// may already be the replacement, or hold bits that decoding drops, and then the token still opens.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>A token of the same length that decodes to other bytes.</returns>
    public static string Of(string token)
    {
        var middle = token.Length / 2;

        return string.Concat(token.AsSpan(0, middle), token[middle] == 'A' ? "B" : "A", token.AsSpan(middle + 1));
    }
}
