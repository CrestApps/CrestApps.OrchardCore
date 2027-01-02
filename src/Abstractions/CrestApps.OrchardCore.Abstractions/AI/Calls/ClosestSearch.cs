namespace CrestApps.OrchardCore.AI.Calls;

/// <summary>
/// Searches a list for an AI tool. The words a model gives often belong to different records, such as a product and its
/// supplier, or a customer and a month, and no record has them all. The search then falls back to the records that have as
/// many of the words as possible, and says so.
/// </summary>
public static class ClosestSearch
{
    // Each word is one or two more queries, and only a search that finds nothing needs them.
    private const int MaxWords = 8;

    /// <summary>
    /// Runs a search, and runs it again with fewer words when nothing has all of them.
    /// </summary>
    /// <typeparam name="TResult">What the search returns.</typeparam>
    /// <param name="search">What to search for, or <see langword="null"/>.</param>
    /// <param name="runAsync">Runs the search with the words it is given.</param>
    /// <param name="count">Counts everything a search found, on all its pages.</param>
    /// <returns>
    /// The result, and a note for the model when words were left out; the note is <see langword="null"/> otherwise.
    /// </returns>
    public static async Task<(TResult Result, string Note)> RunAsync<TResult>(string search, Func<string, Task<TResult>> runAsync, Func<TResult, int> count)
    {
        ArgumentNullException.ThrowIfNull(runAsync);
        ArgumentNullException.ThrowIfNull(count);

        var result = await runAsync(search);

        if (count(result) > 0)
        {
            return (result, null);
        }

        var words = (search ?? string.Empty)
            .Split((char[])null, StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxWords)
            .ToArray();

        if (words.Length < 2)
        {
            return (result, null);
        }

        // The word the fewest records have says the most, so it is kept first: "the" never pushes out a name.
        var found = new List<(string Word, TResult Result, int Count)>();

        foreach (var word in words)
        {
            var alone = await runAsync(word);

            if (count(alone) > 0)
            {
                found.Add((word, alone, count(alone)));
            }
        }

        if (found.Count == 0)
        {
            return (result, null);
        }

        var ordered = found.OrderBy(item => item.Count).ToArray();
        var kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ordered[0].Word };
        var closest = ordered[0].Result;

        foreach (var (word, _, _) in ordered.Skip(1))
        {
            var narrowed = await runAsync(Join(words, kept, word));

            if (count(narrowed) > 0)
            {
                kept.Add(word);
                closest = narrowed;
            }
        }

        return (closest, $"Nothing has every word of '{search}'. These have '{Join(words, kept)}'.");
    }

    /// <summary>
    /// Puts the notes of a search together for the model.
    /// </summary>
    /// <param name="notes">The notes; one that is <see langword="null"/> or empty is left out.</param>
    /// <returns>The notes as one text, or <see langword="null"/> when there are none.</returns>
    public static string JoinNotes(params IEnumerable<string> notes)
    {
        ArgumentNullException.ThrowIfNull(notes);

        var given = notes.Where(note => !string.IsNullOrEmpty(note)).ToArray();

        return given.Length == 0
            ? null
            : string.Join(" ", given);
    }

    private static string Join(string[] words, HashSet<string> kept, string added = null)
        => string.Join(' ', words.Where(word => kept.Contains(word) || string.Equals(word, added, StringComparison.OrdinalIgnoreCase)));
}
