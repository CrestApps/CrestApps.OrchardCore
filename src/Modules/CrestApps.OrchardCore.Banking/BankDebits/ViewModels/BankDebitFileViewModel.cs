using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Banking.BankDebits.ViewModels;

/// <summary>
/// Makes a bank file of the debits that wait.
/// </summary>
public class BankDebitFileViewModel
{
    /// <summary>
    /// Gets or sets the ACH originator.
    /// </summary>
    public string OriginatorId { get; set; }

    /// <summary>
    /// Gets or sets the day the money moves, or nothing for the next banking day.
    /// </summary>
    public DateOnly? EffectiveDate { get; set; }

    /// <summary>
    /// Gets or sets the ACH originators to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> OriginatorOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets how many debits wait.
    /// </summary>
    [BindNever]
    public int WaitingCount { get; set; }

    /// <summary>
    /// Gets or sets how much they collect together.
    /// </summary>
    [BindNever]
    public decimal WaitingTotal { get; set; }

    /// <summary>
    /// Gets or sets the editor.
    /// </summary>
    [BindNever]
    public dynamic Editor { get; set; }
}
