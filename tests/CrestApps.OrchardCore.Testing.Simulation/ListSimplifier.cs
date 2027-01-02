namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// Makes a list shorter, for simplifiers.
/// </summary>
public static class ListSimplifier
{
    /// <summary>
    /// Gets the list without its first half, without its second half, without each quarter, and so on down to without each
    /// single item.
    /// </summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <param name="items">The items.</param>
    public static IEnumerable<IReadOnlyList<T>> Remove<T>(IReadOnlyList<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        for (var size = Math.Max(1, (items.Count + 1) / 2); items.Count > 0; size = (size + 1) / 2)
        {
            for (var start = 0; start < items.Count; start += size)
            {
                yield return [.. items.Take(start), .. items.Skip(start + size)];
            }

            if (size == 1)
            {
                yield break;
            }
        }
    }
}
