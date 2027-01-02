namespace CrestApps.OrchardCore.Verification.Inventory;

/// <summary>
/// The names that only one of two sides has.
/// </summary>
/// <param name="Added">The names only the newer side has.</param>
/// <param name="Removed">The names only the older side has.</param>
internal sealed record NameChanges(IReadOnlyList<string> Added, IReadOnlyList<string> Removed)
{
    /// <summary>
    /// Compares two lists of names.
    /// </summary>
    /// <param name="before">The names of the older side.</param>
    /// <param name="after">The names of the newer side.</param>
    public static NameChanges Between(
        IEnumerable<string> before,
        IEnumerable<string> after)
    {
        var old = before.ToHashSet(StringComparer.Ordinal);
        var current = after.ToHashSet(StringComparer.Ordinal);

        return new NameChanges(
            [.. current.Except(old).Order(StringComparer.Ordinal)],
            [.. old.Except(current).Order(StringComparer.Ordinal)]);
    }
}
