namespace CrestApps.OrchardCore.Expenses.Models;

/// <summary>
/// The settings of expenses, under Settings &gt; Expenses.
/// </summary>
public sealed class ExpenseSettings
{
    /// <summary>
    /// Gets or sets the pay code reimbursements are paid under, or <see langword="null"/> to give payroll no pay inputs.
    /// </summary>
    public string ReimbursementPayCodeId { get; set; }

    /// <summary>
    /// Gets or sets how many days of difference still count as the same day when looking for duplicate expenses.
    /// </summary>
    public int DuplicateWindowDays { get; set; }
}
