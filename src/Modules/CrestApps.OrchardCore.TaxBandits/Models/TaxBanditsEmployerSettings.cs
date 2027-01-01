using CrestApps.OrchardCore.Core.Security;

namespace CrestApps.OrchardCore.TaxBandits.Models;

/// <summary>
/// What TaxBandits needs to know of an employer that Payroll doesn't, stored on the employer.
/// </summary>
public sealed class TaxBanditsEmployerSettings
{
    /// <summary>
    /// Gets or sets the kind of business, one of <see cref="TaxBanditsBusinessTypes"/>.
    /// </summary>
    public string BusinessType { get; set; }

    /// <summary>
    /// Gets or sets the title of the person who signs, one the Internal Revenue Service allows for that kind of business.
    /// </summary>
    public string SignerTitle { get; set; }

    /// <summary>
    /// Gets or sets whose PIN signs the returns.
    /// </summary>
    public TaxBanditsSignatureMethod SignatureMethod { get; set; }

    /// <summary>
    /// Gets or sets the protected PIN.
    /// </summary>
    public string Pin { get; set; }

    /// <summary>
    /// Gets or sets the name of the Orchard Core secret that holds the PIN. It wins over the protected value.
    /// </summary>
    public string PinSecretName { get; set; }

    /// <summary>
    /// Gets or sets the kind of employer Form W-3 reports, one of <see cref="TaxBanditsEmployerKinds.Employers"/>, or
    /// <see langword="null"/> for <see cref="TaxBanditsEmployerKinds.DefaultEmployer"/>.
    /// </summary>
    public string KindOfEmployer { get; set; }

    /// <summary>
    /// Gets or sets the kind of payer Form W-3 reports, one of <see cref="TaxBanditsEmployerKinds.Payers"/>, or
    /// <see langword="null"/> for <see cref="TaxBanditsEmployerKinds.DefaultPayer"/>.
    /// </summary>
    public string KindOfPayer { get; set; }

    /// <summary>
    /// Gets or sets the number of the payroll processor's license Maine gave, which its unemployment return asks for.
    /// </summary>
    public string MaineProcessorLicense { get; set; }

    internal StoredSecret StoredPin
        => new(Pin, PinSecretName);
}
