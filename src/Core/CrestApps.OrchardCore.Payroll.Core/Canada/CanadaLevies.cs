using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// The payroll taxes only the employer pays to a province: the employer health taxes of Ontario, British Columbia,
/// Manitoba and Newfoundland and Labrador, and Quebec's contributions for labour standards and workforce skills. Each is
/// a rule with no figure of its own; the employer enters the year's from the province's notice.
/// </summary>
public static class CanadaLevies
{
    /// <summary>Ontario's Employer Health Tax.</summary>
    public const string Ontario = "CA-ON-EHT";

    /// <summary>British Columbia's Employer Health Tax.</summary>
    public const string BritishColumbia = "CA-BC-EHT";

    /// <summary>Manitoba's Health and Post Secondary Education Tax Levy.</summary>
    public const string Manitoba = "CA-MB-HEL";

    /// <summary>Newfoundland and Labrador's Health and Post Secondary Education Tax.</summary>
    public const string NewfoundlandAndLabrador = "CA-NL-HAPSET";

    /// <summary>Quebec's contribution related to labour standards.</summary>
    public const string LabourStandards = "CA-QC-LS";

    /// <summary>Quebec's contribution to the Workforce Skills Development and Recognition Fund.</summary>
    public const string WorkforceSkills = "CA-QC-WSDRF";

    /// <summary>Gets the tax codes of the levies.</summary>
    public static IReadOnlyList<string> TaxCodes { get; } = [Ontario, BritishColumbia, Manitoba, NewfoundlandAndLabrador, LabourStandards, WorkforceSkills];

    /// <summary>
    /// Gets an employer's figures for a levy in a year.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <param name="taxCode">The levy's tax code.</param>
    /// <param name="year">The year.</param>
    /// <returns>The figures, or <see langword="null"/> when none were entered.</returns>
    public static CanadaLevy For(Employer employer, string taxCode, int year)
        => employer.GetCanadaSettings().Levies?.FirstOrDefault(levy => levy.Year == year && string.Equals(levy.TaxCode, taxCode, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Works out what a year's payroll owes: the rate on what is above the exemption, less the credit, never below zero.
    /// </summary>
    /// <param name="levy">The employer's figures.</param>
    /// <param name="payroll">The year's payroll the levy is on.</param>
    /// <returns>The amount.</returns>
    public static decimal Due(CanadaLevy levy, decimal payroll)
    {
        ArgumentNullException.ThrowIfNull(levy);

        var due = Math.Round(Math.Max(0m, payroll - levy.Exemption) * levy.Rate / 100m, 2, MidpointRounding.AwayFromZero) - levy.Credit;

        return Math.Max(0m, due);
    }

    /// <summary>
    /// Gets the percent each pay accrues, so the pays of the estimated payroll come to what that payroll owes. Without
    /// an exemption or a credit it is the rate.
    /// </summary>
    /// <param name="levy">The employer's figures.</param>
    /// <returns>The percent.</returns>
    public static decimal AccrualRate(CanadaLevy levy)
    {
        ArgumentNullException.ThrowIfNull(levy);

        if (levy.Exemption == 0 && levy.Credit == 0)
        {
            return levy.Rate;
        }

        return levy.EstimatedPayroll is > 0 and { } estimate ? Math.Round(Due(levy, estimate) / estimate * 100m, 8, MidpointRounding.AwayFromZero) : 0m;
    }
}

/// <summary>
/// An employer's figures for a levy in a year, from the province's notice or guide.
/// </summary>
public sealed class CanadaLevy
{
    /// <summary>
    /// Gets or sets the levy's tax code, one of <see cref="CanadaLevies.TaxCodes"/>.
    /// </summary>
    public string TaxCode { get; set; }

    /// <summary>
    /// Gets or sets the year the figures are for.
    /// </summary>
    public int Year { get; set; }

    /// <summary>
    /// Gets or sets the rate, a percent.
    /// </summary>
    public decimal Rate { get; set; }

    /// <summary>
    /// Gets or sets the payroll of the year the levy isn't owed on, the employer's part when it shares it with
    /// associated employers; 0 for none.
    /// </summary>
    public decimal Exemption { get; set; }

    /// <summary>
    /// Gets or sets the year's estimated payroll, which spreads the exemption and the credit over the pays. Required with
    /// either.
    /// </summary>
    public decimal? EstimatedPayroll { get; set; }

    /// <summary>
    /// Gets or sets what is taken off the year's levy, such as eligible training spending for the workforce skills
    /// contribution; 0 for nothing.
    /// </summary>
    public decimal Credit { get; set; }
}

/// <summary>
/// Gives each levy's accrual rate to the taxes of a pay. A year with no figures gives none, so the pay stops until they
/// are entered.
/// </summary>
public sealed class CanadaLevyValues : IEmployerTaxValueProvider
{
    /// <inheritdoc />
    public IEnumerable<IncomeTaxPayerValue> List(Employer employer, DateOnly day)
        => (employer.GetCanadaSettings().Levies ?? [])
            .Where(levy => levy.Year == day.Year && !string.IsNullOrEmpty(levy.TaxCode))
            .Select(levy => new IncomeTaxPayerValue { TaxCode = levy.TaxCode, Value = CanadaLevies.AccrualRate(levy) });
}
