using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.TaxBandits.ViewModels;

/// <summary>
/// The choices of a return that goes through TaxBandits.
/// </summary>
public class TaxBanditsSubmissionViewModel
{
    /// <summary>Gets or sets how the balance due is paid.</summary>
    public string BalancePayment { get; set; }

    /// <summary>Gets or sets what becomes of the overpayment.</summary>
    public string Overpayment { get; set; }

    /// <summary>Gets or sets the state unemployment tax was paid to.</summary>
    public string UnemploymentState { get; set; }

    /// <summary>
    /// Gets or sets what an adjustment on the form corrects.
    /// </summary>
    public string Explanation { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether to ask what an adjustment corrects.
    /// </summary>
    [BindNever]
    public bool AsksExplanation { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the employer approved TaxBandits on the site of Vermont's Department of Labor.
    /// </summary>
    public bool VermontApproved { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether to ask for that approval.
    /// </summary>
    [BindNever]
    public bool AsksVermontApproval { get; set; }

    /// <summary>Gets or sets why payments are exempt from FUTA tax.</summary>
    public IList<string> ExemptPayments { get; set; } = [];

    /// <summary>Gets or sets the ways to pay, or none when nothing is due.</summary>
    [BindNever]
    public IList<SelectListItem> BalancePayments { get; set; } = [];

    /// <summary>Gets or sets what can become of an overpayment, or none without one.</summary>
    [BindNever]
    public IList<SelectListItem> Overpayments { get; set; } = [];

    /// <summary>Gets or sets the states, or none when the form lists its own.</summary>
    [BindNever]
    public IList<SelectListItem> UnemploymentStates { get; set; } = [];

    /// <summary>Gets or sets the reasons of exempt payments, or none without any.</summary>
    [BindNever]
    public IList<SelectListItem> ExemptReasons { get; set; } = [];
}
