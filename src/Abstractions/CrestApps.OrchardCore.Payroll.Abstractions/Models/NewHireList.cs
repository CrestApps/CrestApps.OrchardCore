namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// The hires of a period.
/// </summary>
public sealed class NewHireList
{
    /// <summary>
    /// Gets or sets the hires, by hire date.
    /// </summary>
    public IReadOnlyList<NewHire> Hires { get; set; } = [];

    /// <summary>
    /// Gets or sets how many employees have no hire date, so they can't be in the list.
    /// </summary>
    public int WithoutHireDate { get; set; }
}
