namespace CrestApps.OrchardCore.Reports.Models;

/// <summary>
/// The order a viewer sorted a table column in.
/// </summary>
public enum ReportColumnSort
{
    /// <summary>
    /// The table is not sorted by the column.
    /// </summary>
    None,

    /// <summary>
    /// The table is sorted by the column from smallest to largest.
    /// </summary>
    Ascending,

    /// <summary>
    /// The table is sorted by the column from largest to smallest.
    /// </summary>
    Descending,
}
