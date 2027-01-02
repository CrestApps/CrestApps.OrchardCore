namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// Remembers since when something has been the case, and says when that is too long.
/// </summary>
internal sealed class Since
{
    private readonly Dictionary<string, DateTime> _since = new(StringComparer.Ordinal);

    /// <summary>
    /// Takes what is the case now.
    /// </summary>
    /// <param name="keys">Who or what it is the case for. What is missing is over.</param>
    /// <param name="now">The moment.</param>
    /// <param name="bound">How long it may last.</param>
    /// <returns>For whom it has lasted longer.</returns>
    public IReadOnlyList<string> GetOverdue(IEnumerable<string> keys, DateTime now, TimeSpan bound)
    {
        var current = keys.ToHashSet(StringComparer.Ordinal);

        foreach (var gone in _since.Keys.Where(key => !current.Contains(key)).ToArray())
        {
            _since.Remove(gone);
        }

        foreach (var key in current)
        {
            _since.TryAdd(key, now);
        }

        return [.. _since.Where(item => now - item.Value > bound).Select(item => item.Key).Order(StringComparer.Ordinal)];
    }
}
