namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// A row of a table that goes with a filing.
/// </summary>
public sealed class PayrollFilingScheduleRow
{
    /// <summary>Gets or sets what the row is, such as a state, a day or a line.</summary>
    public string Label { get; set; }

    /// <summary>
    /// Gets or sets what the row is in the invariant culture, for a file or a filing channel that reads the table: a day
    /// such as 2026-10-02, a month's number, or <see langword="null"/> for a row that only people read, such as a total.
    /// </summary>
    public string Key { get; set; }

    /// <summary>Gets or sets the amounts as text in the invariant culture, an empty text for a cell that is left blank.</summary>
    public IList<string> Amounts { get; set; } = [];
}
