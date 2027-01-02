using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// The payroll taxes only the employer pays to a province: the employer health taxes of Ontario, British Columbia,
/// Manitoba and Newfoundland and Labrador, and Quebec's contributions for labour standards and workforce skills. Each is
/// a rule with no figure of its own; the employer enters the year's from the province's notice. Which ones there are is
/// data: the agencies with <see cref="TaxAgency.EmployerLevy"/>.
/// </summary>
public static class CanadaLevies
{
    /// <summary>
    /// Gets the tax codes of the levies: those of the agencies that take one.
    /// </summary>
    /// <param name="agencies">The agencies on record.</param>
    /// <returns>The tax codes, without regard to case.</returns>
    public static IReadOnlySet<string> TaxCodes(IEnumerable<TaxAgency> agencies)
    {
        ArgumentNullException.ThrowIfNull(agencies);

        return agencies.Where(agency => agency.EmployerLevy).Select(agency => agency.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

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
