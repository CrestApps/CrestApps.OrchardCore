using CrestApps.OrchardCore.Banking.BankDebits.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Banking.BankDebits.ViewModels;

/// <summary>
/// Records what a person did about a debit that waited for one.
/// </summary>
public class BankDebitReviewViewModel
{
    /// <summary>
    /// Gets or sets the debit.
    /// </summary>
    [BindNever]
    public BankDebit Debit { get; set; }

    /// <summary>
    /// Gets or sets what the person did.
    /// </summary>
    public string Note { get; set; }

    /// <summary>
    /// Gets or sets the editor.
    /// </summary>
    [BindNever]
    public dynamic Editor { get; set; }
}
