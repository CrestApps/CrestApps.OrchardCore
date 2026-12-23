using CrestApps.OrchardCore.Banking.BankDebits.Models;

namespace CrestApps.OrchardCore.Banking.BankDebits.ViewModels;

/// <summary>
/// One bank debit.
/// </summary>
public class BankDebitDetailsViewModel
{
    /// <summary>
    /// Gets or sets the debit.
    /// </summary>
    public BankDebit Debit { get; set; }

    /// <summary>
    /// Gets or sets how it is shown.
    /// </summary>
    public dynamic Shape { get; set; }

    /// <summary>
    /// Gets or sets whether the person may change it.
    /// </summary>
    public bool CanManage { get; set; }
}
