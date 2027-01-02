namespace CrestApps.OrchardCore.Rates.Core.Services;

/// <summary>
/// The form work role codes are kept and compared in.
/// </summary>
public static class WorkRoleCodes
{
    /// <summary>
    /// The longest code.
    /// </summary>
    public const int MaxLength = 50;

    /// <summary>
    /// Trims a code and makes it upper case.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>The code, or <see langword="null"/> when empty.</returns>
    public static string Normalize(string code)
    {
        var text = code?.Trim();

        return string.IsNullOrEmpty(text) ? null : text.ToUpperInvariant();
    }
}
