using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Core.Canada;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// Gives the Canadian agencies (<see cref="TaxAgency"/> records) what an employer entered of their rules: the public
/// holidays and the amounts each remitter type starts at, which the agencies' guides say and no recipe ships
/// (<see cref="CanadaRemittanceRules"/>). A levy whose registration has no schedule has no due date here.
/// </summary>
public sealed class CanadaTaxAgencies : IEmployerTaxAgencyConfigurator
{
    /// <summary>The jurisdiction of the CRA's registration.</summary>
    public const string Federal = "CA";

    /// <summary>The jurisdiction of Revenu Québec's registration.</summary>
    public const string Quebec = CanadaIncomeTax.Quebec;

    /// <inheritdoc />
    public void Configure(Employer employer, IReadOnlyList<TaxAgency> agencies)
    {
        ArgumentNullException.ThrowIfNull(employer);
        ArgumentNullException.ThrowIfNull(agencies);

        var rules = employer.GetCanadaSettings().Remittances ?? new CanadaRemittanceRules();

        foreach (var agency in agencies.Where(agency => IsCanadian(agency.Jurisdiction)))
        {
            agency.MovesToWorkingDay = rules.MovesToWorkingDay;
            agency.PublicHolidays = rules.PublicHolidays ?? [];

            if (agency.EmployerLevy)
            {
                agency.NoDueDate = !employer.Registrations.Any(registration =>
                    string.Equals(registration.Jurisdiction, agency.Jurisdiction, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrEmpty(registration.DepositFrequency)
                    && (string.Equals(registration.Agency, agency.Code, StringComparison.OrdinalIgnoreCase) || string.Equals(registration.Agency, agency.Name, StringComparison.OrdinalIgnoreCase)));
            }
            else if (string.Equals(agency.Jurisdiction, Federal, StringComparison.OrdinalIgnoreCase) || string.Equals(agency.Jurisdiction, Quebec, StringComparison.OrdinalIgnoreCase))
            {
                agency.Lookback = Lookback(rules);
            }
        }
    }

    // A remitter's type follows the average month of the second preceding year. Without the agency's amounts there is
    // nothing to suggest.
    private static TaxDepositLookback Lookback(CanadaRemittanceRules rules)
    {
        if (rules.MonthlyUpTo is not { } monthly || rules.TwiceMonthlyUpTo is not { } twiceMonthly)
        {
            return null;
        }

        var bands = new List<TaxDepositLookbackBand>();

        if (rules.QuarterlyUpTo is { } quarterly)
        {
            bands.Add(new TaxDepositLookbackBand { UpTo = quarterly, Schedule = DepositSchedules.QuarterlyMidMonth });
        }

        bands.Add(new TaxDepositLookbackBand { UpTo = monthly, Schedule = DepositSchedules.Monthly });
        bands.Add(new TaxDepositLookbackBand { UpTo = twiceMonthly, Schedule = DepositSchedules.TwiceMonthly });
        bands.Add(new TaxDepositLookbackBand { Schedule = DepositSchedules.FourTimesMonthly });

        return new TaxDepositLookback { Period = TaxLookbackPeriods.SecondPrecedingYear, MonthlyAverage = true, Bands = bands };
    }

    private static bool IsCanadian(string jurisdiction)
        => string.Equals(jurisdiction, Federal, StringComparison.OrdinalIgnoreCase) || jurisdiction?.StartsWith("CA-", StringComparison.OrdinalIgnoreCase) == true;
}
