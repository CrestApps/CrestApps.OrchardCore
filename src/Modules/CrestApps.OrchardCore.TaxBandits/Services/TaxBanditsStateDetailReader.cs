using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Reads the pay runs behind a state's return: what was withheld on each pay day and of each person.
/// </summary>
public sealed class TaxBanditsStateDetailReader
{
    private readonly PayrollFilingContextLoader _loader;
    private readonly ITaxFormManager _forms;
    private readonly ITaxAgencyManager _agencies;
    private readonly IStaffMemberManager _staff;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxBanditsStateDetailReader"/> class.
    /// </summary>
    /// <param name="loader">The pay runs of a filing.</param>
    /// <param name="forms">The tax forms.</param>
    /// <param name="agencies">The tax agencies.</param>
    /// <param name="staff">The staff members.</param>
    public TaxBanditsStateDetailReader(PayrollFilingContextLoader loader, ITaxFormManager forms, ITaxAgencyManager agencies, IStaffMemberManager staff)
    {
        _loader = loader;
        _forms = forms;
        _agencies = agencies;
        _staff = staff;
    }

    /// <summary>
    /// Reads the pay runs behind a return.
    /// </summary>
    /// <param name="filing">The filing.</param>
    /// <param name="employer">The employer.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The detail, or <see langword="null"/> when the form is no longer on record.</returns>
    public async Task<TaxBanditsStateDetail> ReadAsync(PayrollFiling filing, Employer employer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filing);
        ArgumentNullException.ThrowIfNull(employer);

        if (await _forms.FindByNameAsync(filing.Form, cancellationToken) is not { } form)
        {
            return null;
        }

        var state = filing.Form[..5].ToUpperInvariant();
        var from = new DateOnly(filing.Year, filing.Quarter == 0 ? 1 : (filing.Quarter * 3) - 2, 1);
        var to = from.AddMonths(filing.Quarter == 0 ? 12 : 3).AddDays(-1);
        var context = await _loader.LoadAsync(employer, filing, from, to, cancellationToken);
        var statements = PayrollTaxFormFiling.Reported(form, context);
        var incomeTax = $"{state}-SIT";
        var days = statements
            .GroupBy(statement => statement.PayDate)
            .Select(day => (Day: day.Key, Amount: PayrollFilingSums.Tax(day, incomeTax)))
            .OrderBy(day => day.Day)
            .ToList();
        var entered = FederalLiabilitySchedule.Entered(days.Select(day => day.Amount));
        var people = new List<TaxBanditsStatePerson>();
        var partTime = 0;

        foreach (var paid in statements.GroupBy(statement => (statement.ProfileId, statement.StaffMemberId)))
        {
            var member = string.IsNullOrEmpty(paid.Key.StaffMemberId) ? null : await _staff.FindByIdAsync(paid.Key.StaffMemberId, cancellationToken);

            partTime += member is null or { EmploymentType: EmploymentType.FullTime } ? 0 : 1;
            people.Add(new TaxBanditsStatePerson(context.Profiles.GetValueOrDefault(paid.Key.ProfileId ?? string.Empty), member?.DisplayName)
            {
                InsuredWages = PayrollFilingSums.Subject(paid, $"{state}-SUI"),
                TaxableWages = PayrollFilingSums.Taxable(paid, $"{state}-SUI"),
                FederalWages = PayrollFilingSums.Wages(paid, context.Codes, IncomeTaxCategories.IncomeTax, context.StateRules),
                Tax = PayrollFilingSums.Tax(paid, incomeTax),
                CityTax = PayrollFilingSums.Tax(paid, "US-NY-NYC-*"),
                YonkersTax = PayrollFilingSums.Tax(paid, "US-NY-YON-*"),
            });
        }

        return new TaxBanditsStateDetail
        {
            Schedule = await ScheduleAsync(employer, state, cancellationToken),
            Days = [.. days.Select((day, index) => (day.Day, Amount: entered[index])).Where(day => day.Amount != 0)],
            Deposits = [.. context.Deposits.Where(deposit => PayrollFilingSums.Deposited([deposit], state, TaxLiabilityGroups.Withholding) != 0)],
            People = [.. people.OrderBy(person => person.Name, StringComparer.CurrentCultureIgnoreCase)],
            PartTime = partTime,
            UnemploymentRate = employer.TaxValues?.FirstOrDefault(value => string.Equals(value.TaxCode, $"{state}-SUI", StringComparison.OrdinalIgnoreCase))?.RateOn(to),
        };
    }

    private async Task<string> ScheduleAsync(Employer employer, string jurisdiction, CancellationToken cancellationToken)
    {
        var agency = await _agencies.FindAsync(jurisdiction, TaxLiabilityGroups.Withholding, cancellationToken) ?? new TaxAgency { Jurisdiction = jurisdiction, Group = TaxLiabilityGroups.Withholding };
        var schedule = TaxLiabilityService.ScheduleOf(employer, agency);

        // The state follows the schedule of the federal taxes.
        return schedule == DepositSchedules.Federal && jurisdiction != UnitedStatesTaxForms.Jurisdiction
            ? await ScheduleAsync(employer, UnitedStatesTaxForms.Jurisdiction, cancellationToken)
            : schedule;
    }
}
