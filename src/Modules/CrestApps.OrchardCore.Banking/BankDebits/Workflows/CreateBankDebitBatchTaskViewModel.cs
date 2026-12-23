using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Banking.BankDebits.Workflows;

/// <summary>
/// Edits the Create Bank Debit Batch task.
/// </summary>
public class CreateBankDebitBatchTaskViewModel
{
    /// <summary>
    /// Gets or sets the ACH originator.
    /// </summary>
    public string OriginatorId { get; set; }

    /// <summary>
    /// Gets or sets the ACH originators to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> OriginatorOptions { get; set; } = [];
}
