using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.TaxBandits.ViewModels;

/// <summary>
/// The choices of a Form 941-X that goes through TaxBandits.
/// </summary>
public class TaxBanditsCorrectionViewModel
{
    /// <summary>Gets or sets the day the mistake was found.</summary>
    public DateOnly? FoundOn { get; set; }

    /// <summary>Gets or sets why the amounts change.</summary>
    public string Explanation { get; set; }

    /// <summary>Gets or sets a value indicating whether the Forms W-2 or W-2c were filed or will be.</summary>
    public bool WageStatementsFiled { get; set; }

    /// <summary>Gets or sets a value indicating whether a line nets an amount too low with one too high.</summary>
    public bool NetsBoth { get; set; }

    /// <summary>Gets or sets how the tax due is paid.</summary>
    public string BalancePayment { get; set; }

    /// <summary>Gets or sets what becomes of the tax paid too much.</summary>
    public string OverpaidTax { get; set; }

    /// <summary>Gets or sets what happened with the employees' share of it.</summary>
    public string EmployeeShare { get; set; }

    /// <summary>Gets or sets the ways to pay, or none when nothing is due.</summary>
    [BindNever]
    public IList<SelectListItem> BalancePayments { get; set; } = [];

    /// <summary>Gets or sets what can become of tax paid too much, or none without any.</summary>
    [BindNever]
    public IList<SelectListItem> OverpaidTaxes { get; set; } = [];

    /// <summary>Gets or sets what can have happened with the employees' share.</summary>
    [BindNever]
    public IList<SelectListItem> EmployeeShares { get; set; } = [];
}
