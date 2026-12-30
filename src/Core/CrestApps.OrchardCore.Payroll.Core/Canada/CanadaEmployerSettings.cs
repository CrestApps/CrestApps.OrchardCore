using CrestApps.Core;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// An employer's answers the Canadian slips and employer levies need that no pay statement holds, stored on the employer.
/// </summary>
public sealed class CanadaEmployerSettings
{
    /// <summary>The lowest dental benefits code.</summary>
    public const int FirstDentalBenefitsCode = 1;

    /// <summary>The highest dental benefits code.</summary>
    public const int LastDentalBenefitsCode = 5;

    /// <summary>
    /// Gets or sets the T4's box 45, the employer-offered dental benefits the employees could have had on December 31:
    /// 1 none, 2 the employee only, 3 the employee, a spouse and dependent children, 4 the employee and a spouse, 5 the
    /// employee and dependent children. Required on every T4 slip.
    /// </summary>
    public int? DentalBenefitsCode { get; set; }

    /// <summary>
    /// Gets or sets the employer's figures for the provinces' employer levies, one for each levy and year.
    /// </summary>
    public IList<CanadaLevy> Levies { get; set; } = [];

    /// <summary>
    /// Gets or sets what the employer entered of the CRA's and Revenu Québec's remittance rules.
    /// </summary>
    public CanadaRemittanceRules Remittances { get; set; } = new();

    /// <summary>
    /// Gets whether a code is one of the CRA's.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsDentalBenefitsCode(int? code)
        => code is >= FirstDentalBenefitsCode and <= LastDentalBenefitsCode;
}

/// <summary>
/// The parts of the CRA's and Revenu Québec's remittance rules an employer enters from their guides.
/// </summary>
public sealed class CanadaRemittanceRules
{
    /// <summary>
    /// Gets or sets a value indicating whether a remittance due on a Saturday, a Sunday or a public holiday is due the
    /// next working day. Off, the date stays, which is never late.
    /// </summary>
    public bool MovesToWorkingDay { get; set; }

    /// <summary>
    /// Gets or sets the public holidays the agencies recognize.
    /// </summary>
    public IList<DateOnly> PublicHolidays { get; set; } = [];

    /// <summary>
    /// Gets or sets the average monthly amount up to which an employer can be a quarterly remitter, or
    /// <see langword="null"/>.
    /// </summary>
    public decimal? QuarterlyUpTo { get; set; }

    /// <summary>
    /// Gets or sets the average monthly amount up to which an employer is a regular, monthly remitter.
    /// </summary>
    public decimal? MonthlyUpTo { get; set; }

    /// <summary>
    /// Gets or sets the average monthly amount up to which an employer remits twice a month; four times a month above it.
    /// </summary>
    public decimal? TwiceMonthlyUpTo { get; set; }
}

/// <summary>
/// Reads an employer's <see cref="CanadaEmployerSettings"/>.
/// </summary>
public static class CanadaEmployerSettingsExtensions
{
    /// <summary>
    /// Gets an employer's Canada settings, or empty ones.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <returns>The settings.</returns>
    public static CanadaEmployerSettings GetCanadaSettings(this Employer employer)
        => employer is not null && employer.TryGet<CanadaEmployerSettings>(out var settings) && settings is not null ? settings : new CanadaEmployerSettings();
}
