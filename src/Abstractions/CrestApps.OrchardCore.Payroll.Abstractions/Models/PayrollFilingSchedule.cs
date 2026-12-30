namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// A table that goes with a filing, such as the states of Form 940's Schedule A or the days of Form 941's Schedule B.
/// </summary>
public sealed class PayrollFilingSchedule
{
    /// <summary>Gets or sets the stored name, such as 940-A.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the title shown.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets who the table is about, when it is about one person, or <see langword="null"/>.</summary>
    public string Subject { get; set; }

    /// <summary>
    /// Gets or sets the pay profile of the person whose statement of a correction the table is: their printed statement
    /// has its rows in place of the form's boxes.
    /// </summary>
    public string ProfileId { get; set; }

    /// <summary>Gets or sets the staff member of that person.</summary>
    public string StaffMemberId { get; set; }

    /// <summary>
    /// Gets or sets the jurisdiction of the statement when a person can have one for each, such as a T4 slip for each
    /// province, or <see langword="null"/>.
    /// </summary>
    public string Jurisdiction { get; set; }

    /// <summary>Gets or sets what the reader needs to know of the table, or <see langword="null"/>.</summary>
    public string Note { get; set; }

    /// <summary>Gets or sets what the rows are, such as State.</summary>
    public string RowTitle { get; set; }

    /// <summary>Gets or sets the titles of the amounts, in order.</summary>
    public IList<string> Columns { get; set; } = [];

    /// <summary>Gets or sets the rows.</summary>
    public IList<PayrollFilingScheduleRow> Rows { get; set; } = [];

    /// <summary>Gets or sets the totals of the amounts, in order, or none.</summary>
    public IList<string> Totals { get; set; } = [];
}

/// <summary>
/// A row of a table that goes with a filing.
/// </summary>
public sealed class PayrollFilingScheduleRow
{
    /// <summary>Gets or sets what the row is, such as a state, a day or a line.</summary>
    public string Label { get; set; }

    /// <summary>Gets or sets the amounts as text in the invariant culture, an empty text for a cell that is left blank.</summary>
    public IList<string> Amounts { get; set; } = [];
}
