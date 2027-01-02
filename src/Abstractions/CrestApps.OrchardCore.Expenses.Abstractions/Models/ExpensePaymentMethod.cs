namespace CrestApps.OrchardCore.Expenses.Models;

/// <summary>
/// Who paid an expense.
/// </summary>
public enum ExpensePaymentMethod
{
    /// <summary>The person, who is paid back.</summary>
    Personal,

    /// <summary>A company card, which is not paid back.</summary>
    CompanyCard,
}
