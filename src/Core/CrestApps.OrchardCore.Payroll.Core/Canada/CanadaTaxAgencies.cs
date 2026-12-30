using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// The agencies Canadian source deductions and employer levies are paid to: the CRA, Revenu Québec, and each levy's own.
/// The due dates are those of the general meaning of the schedules. What the agencies' guides say of public holidays and
/// of the amounts each remitter type starts at isn't shipped: the employer enters it (<see cref="CanadaRemittanceRules"/>).
/// A levy whose registration has no schedule has no due date here.
/// </summary>
public sealed class CanadaTaxAgencies : ITaxAgencyProvider, IEmployerTaxAgencyConfigurator
{
    /// <summary>The jurisdiction of the CRA's registration.</summary>
    public const string Federal = "CA";

    /// <summary>The jurisdiction of Revenu Québec's registration.</summary>
    public const string Quebec = "CA-QC";

    /// <inheritdoc />
    /// <remarks>New ones each time: they take an employer's own rules.</remarks>
    public IReadOnlyList<TaxAgency> List()
        =>
        [
            Agency(Federal, "Canada Revenue Agency"),
            Agency(Quebec, "Revenu Québec"),
            Levy("CA-ON", CanadaLevies.Ontario, "Ontario Ministry of Finance (Employer Health Tax)"),
            Levy("CA-BC", CanadaLevies.BritishColumbia, "British Columbia Ministry of Finance (Employer Health Tax)"),
            Levy("CA-MB", CanadaLevies.Manitoba, "Manitoba Finance (Health and Post Secondary Education Tax Levy)"),
            Levy("CA-NL", CanadaLevies.NewfoundlandAndLabrador, "Newfoundland and Labrador Department of Finance (Health and Post Secondary Education Tax)"),
            Levy(Quebec, CanadaLevies.LabourStandards, "Revenu Québec (labour standards)"),
            Levy(Quebec, CanadaLevies.WorkforceSkills, "Revenu Québec (workforce skills development fund)"),
        ];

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

            if (agency.Code is not null)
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

    private static TaxAgency Agency(string jurisdiction, string name)
        => new()
        {
            Jurisdiction = jurisdiction,
            Name = name,
            Schedules = new Dictionary<string, TaxDepositRule>(StringComparer.Ordinal)
            {
                // The general meaning, with the employer's public holidays left out of the working days.
                [DepositSchedules.FourTimesMonthly] = new TaxDepositRule { PartEnds = [7, 14, 21], Due = [new TaxDepositDue { WorkingDays = 3 }] },
            },
        };

    private static TaxAgency Levy(string jurisdiction, string taxCode, string name)
        => new() { Jurisdiction = jurisdiction, Code = taxCode, Name = name, TaxCodes = [taxCode], DefaultSchedule = DepositSchedules.Annual };
}
