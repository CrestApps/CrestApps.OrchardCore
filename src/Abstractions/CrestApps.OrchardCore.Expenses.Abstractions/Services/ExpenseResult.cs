using CrestApps.OrchardCore.Expenses.Models;

namespace CrestApps.OrchardCore.Expenses.Services;

/// <summary>
/// What a report command did.
/// </summary>
public sealed class ExpenseResult
{
    /// <summary>
    /// Gets or sets the report.
    /// </summary>
    public ExpenseReport Report { get; set; }

    /// <summary>
    /// Gets why the command was refused.
    /// </summary>
    public List<string> Errors { get; } = [];

    /// <summary>
    /// Gets whether it was done.
    /// </summary>
    public bool Succeeded => Errors.Count == 0;

    /// <summary>
    /// Refuses the command.
    /// </summary>
    /// <param name="error">Why.</param>
    /// <returns>This result.</returns>
    public ExpenseResult Fail(string error)
    {
        Errors.Add(error);

        return this;
    }
}
