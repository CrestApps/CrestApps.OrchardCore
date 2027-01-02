using CrestApps.OrchardCore.Banking.Disbursements.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Banking.Disbursements.ViewModels;

/// <summary>
/// The page that records that the bank returned a payment.
/// </summary>
public class DisbursementReturnViewModel
{
    /// <summary>
    /// Gets or sets the bank's return code.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets why the bank returned it.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets the payment.
    /// </summary>
    [BindNever]
    public Disbursement Disbursement { get; set; }

    /// <summary>
    /// Gets or sets the editor of the page's fields.
    /// </summary>
    [BindNever]
    public IShape Editor { get; set; }
}
