using CrestApps.Core;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// What the federal forms need to know of an employer that no pay statement holds, stored on the employer.
/// </summary>
public sealed class UnitedStatesEmployerSettings
{
    /// <summary>
    /// Gets or sets the years the Internal Revenue Service told the employer to file Form 944 once a year in place of
    /// Form 941 each quarter.
    /// </summary>
    public IList<int> Form944Years { get; set; } = [];

    /// <summary>
    /// Gets or sets the industry code (NAICS), six digits, that a state's quarterly wage file asks for.
    /// </summary>
    public string IndustryCode { get; set; }

    /// <summary>
    /// Gets or sets the code of the Texas county most of the employer's Texas employees work in, three digits.
    /// </summary>
    public string TexasCountyCode { get; set; }

    /// <summary>
    /// Gets or sets the number of Texas employees who work outside that county.
    /// </summary>
    public int? TexasEmployeesOutsideCounty { get; set; }

    /// <summary>
    /// The data protection purpose of <see cref="SsaSignaturePin"/>.
    /// </summary>
    public const string SsaSignaturePinPurpose = "CrestApps.OrchardCore.Payroll.SsaSignaturePin";

    /// <summary>
    /// Gets or sets the protected employer signature PIN of the Social Security Administration.
    /// </summary>
    public string SsaSignaturePin { get; set; }

    /// <summary>
    /// Gets or sets the name of the Orchard Core secret that holds the PIN. It wins over the protected value.
    /// </summary>
    public string SsaSignaturePinSecretName { get; set; }
}
