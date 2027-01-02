namespace CrestApps.OrchardCore.Expenses.Core.Indexes;

/// <summary>
/// The lengths of the expense index columns.
/// </summary>
public static class ExpenseIndexing
{
    /// <summary>The length of an id.</summary>
    public const int IdLength = 26;

    /// <summary>The length of a kind, a status or a short value.</summary>
    public const int ShortLength = 64;

    /// <summary>The length of an id of another module's record.</summary>
    public const int ForeignIdLength = 64;

    /// <summary>The length of a name.</summary>
    public const int TextLength = 255;

    /// <summary>
    /// Shortens a value to a column's length.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="length">The column's length.</param>
    /// <returns>The value, at most that long.</returns>
    public static string Cut(string value, int length)
        => string.IsNullOrEmpty(value) || value.Length <= length ? value : value[..length];
}
