namespace CrestApps.OrchardCore.YesSql.Core.Services;

/// <summary>
/// Splits what somebody typed in a search box into words, so a search finds a record that has all of them in any order:
/// "wheels chair" finds "Chair wheels do not roll".
/// </summary>
public static class SearchWords
{
    /// <summary>
    /// The most words a search looks for; the rest are left out. Each word is one more condition of the query.
    /// </summary>
    public const int MaxWords = 8;

    /// <summary>
    /// Splits a search into its different words.
    /// </summary>
    /// <param name="search">What was typed, or <see langword="null"/>.</param>
    /// <returns>The words, upper-cased, in the order they were typed; empty when there is none.</returns>
    public static IReadOnlyList<string> Split(string search)
        => SplitAsTyped(search?.ToUpperInvariant());

    /// <summary>
    /// Splits a search into its different words, for an index that keeps its text as it was written.
    /// </summary>
    /// <param name="search">What was typed, or <see langword="null"/>.</param>
    /// <returns>The words, in the order they were typed; empty when there is none.</returns>
    public static IReadOnlyList<string> SplitAsTyped(string search)
        => string.IsNullOrWhiteSpace(search)
            ? []
            : search.Split((char[])null, StringSplitOptions.RemoveEmptyEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(MaxWords)
                .ToArray();
}
