namespace CrestApps.OrchardCore.Expenses.Workflows;

/// <summary>
/// The settings of the Expenses tasks; each task uses the ones it has.
/// </summary>
public class ExpensesTaskViewModel
{
    /// <summary>Gets or sets the report's id.</summary>
    public string Report { get; set; }

    /// <summary>Gets or sets the ids of items to reject.</summary>
    public string RejectedItems { get; set; }

    /// <summary>Gets or sets a reason.</summary>
    public string Reason { get; set; }

    /// <summary>Gets or sets a payment reference.</summary>
    public string Reference { get; set; }

    /// <summary>Gets or sets an expense category, by id or name.</summary>
    public string ExpenseCategory { get; set; }

    /// <summary>Gets or sets whether something is on: true or false.</summary>
    public string Enabled { get; set; }

    /// <summary>Gets or sets a mileage rate's name.</summary>
    public string RateName { get; set; }

    /// <summary>Gets or sets a rate.</summary>
    public string Rate { get; set; }

    /// <summary>Gets or sets a currency.</summary>
    public string Currency { get; set; }

    /// <summary>Gets or sets a first day, yyyy-MM-dd.</summary>
    public string EffectiveFrom { get; set; }
}
