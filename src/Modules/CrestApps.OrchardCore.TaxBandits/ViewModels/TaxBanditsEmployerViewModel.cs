using CrestApps.OrchardCore.TaxBandits.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.TaxBandits.ViewModels;

/// <summary>
/// The TaxBandits card of an employer.
/// </summary>
public class TaxBanditsEmployerViewModel
{
    /// <summary>Gets or sets the kind of business and the title of the person who signs, as <c>CORP|PRESIDENT</c>.</summary>
    public string Signer { get; set; }

    /// <summary>Gets or sets whose PIN signs.</summary>
    public TaxBanditsSignatureMethod SignatureMethod { get; set; }

    /// <summary>Gets or sets the PIN as posted.</summary>
    public SecretInputViewModel Pin { get; set; }

    /// <summary>Gets or sets whether the stored PIN is removed.</summary>
    public bool RemovePin { get; set; }

    /// <summary>Gets or sets the kind of employer of Form W-3.</summary>
    public string KindOfEmployer { get; set; }

    /// <summary>Gets or sets the kind of payer of Form W-3.</summary>
    public string KindOfPayer { get; set; }

    /// <summary>Gets or sets the number of Maine's payroll processor license.</summary>
    public string MaineProcessorLicense { get; set; }

    /// <summary>Gets or sets whether to ask for it: only an employer registered in Maine needs it.</summary>
    [BindNever]
    public bool AsksMaineProcessorLicense { get; set; }

    /// <summary>Gets or sets whether a PIN is stored.</summary>
    [BindNever]
    public bool HasPin { get; set; }

    /// <summary>Gets or sets the titles offered, by kind of business.</summary>
    [BindNever]
    public IList<SelectListItem> Signers { get; set; } = [];

    /// <summary>Gets or sets the signature methods offered.</summary>
    [BindNever]
    public IList<SelectListItem> SignatureMethods { get; set; } = [];

    /// <summary>Gets or sets the kinds of employer offered.</summary>
    [BindNever]
    public IList<SelectListItem> KindsOfEmployer { get; set; } = [];

    /// <summary>Gets or sets the kinds of payer offered.</summary>
    [BindNever]
    public IList<SelectListItem> KindsOfPayer { get; set; } = [];
}
