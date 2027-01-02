namespace CrestApps.OrchardCore.Expenses.ViewModels;

/// <summary>
/// The Expenses card of an agreement's editor.
/// </summary>
public class AgreementExpenseTermsViewModel
{
    public bool Billable { get; set; } = true;

    public decimal MarkupPercent { get; set; }

    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public bool FixedPrice { get; set; }
}
