using System.Globalization;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// The default <see cref="IPayrollTaxDueService"/>.
/// </summary>
public sealed class PayrollTaxDueService : IPayrollTaxDueService
{
    private readonly ITaxLiabilityService _liabilities;
    private readonly IPayrollFilingService _filings;
    private readonly IPayrollFilingManager _filingManager;
    private readonly IEmployerManager _employers;
    private readonly PayStatementStore _statements;
    private readonly IPayProfileManager _profiles;
    private readonly TaxDepositCalendar _calendar;
    private readonly ITaxAgencyManager _agencies;
    private readonly ILocalClock _localClock;
    private readonly IStringLocalizerFactory _localizerFactory;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayrollTaxDueService"/> class.
    /// </summary>
    /// <param name="liabilities">The liabilities.</param>
    /// <param name="filings">The forms.</param>
    /// <param name="filingManager">The filings.</param>
    /// <param name="employers">The employers.</param>
    /// <param name="statements">The statements.</param>
    /// <param name="profiles">The pay profiles.</param>
    /// <param name="calendar">The deposit calendar.</param>
    /// <param name="agencies">The agencies, for their working days.</param>
    /// <param name="localClock">The site's clock, for its day.</param>
    /// <param name="localizerFactory">Localizes the names of the forms.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PayrollTaxDueService(
        ITaxLiabilityService liabilities,
        IPayrollFilingService filings,
        IPayrollFilingManager filingManager,
        IEmployerManager employers,
        PayStatementStore statements,
        IPayProfileManager profiles,
        TaxDepositCalendar calendar,
        ITaxAgencyManager agencies,
        ILocalClock localClock,
        IStringLocalizerFactory localizerFactory,
        IStringLocalizer<PayrollTaxDueService> stringLocalizer)
    {
        _liabilities = liabilities;
        _filings = filings;
        _filingManager = filingManager;
        _employers = employers;
        _statements = statements;
        _profiles = profiles;
        _calendar = calendar;
        _agencies = agencies;
        _localClock = localClock;
        _localizerFactory = localizerFactory;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task<bool> ExpectsAsync(Employer employer, IPayrollFilingForm form, int quarter, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(employer);
        ArgumentNullException.ThrowIfNull(form);

        return form.IsFiledFor(quarter, ScheduleOf(employer, form, await _agencies.ListAsync(cancellationToken)));
    }

    private static string ScheduleOf(Employer employer, IPayrollFilingForm form, IReadOnlyList<TaxAgency> agencies)
        => TaxLiabilityService.ScheduleOf(employer, agencies
            .FirstOrDefault(agency => agency.Code is null && agency.Group == TaxLiabilityGroups.Withholding && string.Equals(agency.Jurisdiction, form.Jurisdiction, StringComparison.OrdinalIgnoreCase))
            ?? new TaxAgency { Jurisdiction = form.Jurisdiction });

    /// <inheritdoc />
    public async Task<IReadOnlyList<PayrollTaxDue>> ListAsync(Employer employer, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(employer);

        var due = new List<PayrollTaxDue>();

        foreach (var period in await _liabilities.ListDueAsync(employer.ItemId, from, to, cancellationToken))
        {
            due.Add(new PayrollTaxDue(period.Key, employer.ItemId, period.DueDate, Title(period), false, period.PeriodStart.Year));
        }

        var people = await _profiles.ListByEmployersAsync([employer.ItemId], cancellationToken);
        var agencies = await _agencies.ListAsync(cancellationToken);
        var paidIn = new Dictionary<(DateOnly First, DateOnly Last), List<EmployeePayProfile>>();

        foreach (var form in (await _filings.FormsForAsync(employer, cancellationToken)).Where(form => form.DueMonths is not null))
        {
            var schedule = ScheduleOf(employer, form, agencies);

            for (var year = from.Year - 1; year <= to.Year; year++)
            {
                for (var quarter = form.IsQuarterly ? 1 : 0; quarter <= (form.IsQuarterly ? 4 : 0); quarter++)
                {
                    var first = new DateOnly(year, form.IsQuarterly ? ((quarter - 1) * 3) + 1 : 1, 1);
                    var last = first.AddMonths(form.IsQuarterly ? 3 : 12).AddDays(-1);
                    var day = DueDate(form, last, agencies);

                    // A form of a period with nobody it reports on is left out: whether it must be filed anyway is the
                    // agency's rule.
                    if (day < from || day > to
                        || !form.IsFiledFor(quarter, schedule)
                        || await _filingManager.FindCurrentAsync(employer.ItemId, form.Name, year, quarter, cancellationToken) is { Status: PayrollFilingStatus.Filed }
                        || await PaidAsync(first, last) is not { Count: > 0 } paid
                        || !form.IsExpected(employer, year, paid))
                    {
                        continue;
                    }

                    var name = _localizerFactory.Localize(form.DisplayName).Value;

                    due.Add(new PayrollTaxDue(
                        $"{employer.ItemId}:{form.Name}:{year}:{quarter}",
                        employer.ItemId,
                        day,
                        quarter == 0 ? S["File {0} for {1}", name, year].Value : S["File {0} for quarter {1} of {2}", name, quarter, year].Value,
                        true,
                        year));
                }
            }
        }

        return [.. due.OrderBy(item => item.DueDate).ThenBy(item => item.IsFiling).ThenBy(item => item.Title, StringComparer.CurrentCulture)];

        async Task<List<EmployeePayProfile>> PaidAsync(DateOnly first, DateOnly last)
        {
            if (!paidIn.TryGetValue((first, last), out var paid))
            {
                var staff = await _statements.ListPaidStaffAsync(employer.ItemId, first, last, cancellationToken);

                paidIn[(first, last)] = paid = [.. people.Where(profile => staff.Contains(profile.StaffMemberId ?? string.Empty))];
            }

            return paid;
        }
    }

    private string Title(TaxLiabilityPeriod period)
    {
        var amount = period.Balance.ToString("N2", CultureInfo.CurrentCulture);

        return period.Group switch
        {
            TaxLiabilityGroups.Unemployment => S["Deposit {0} unemployment taxes: {1}", period.Jurisdiction, amount],
            TaxLiabilityGroups.FarmWithholding => S["Deposit {0} withholding of farm workers: {1}", period.Jurisdiction, amount],
            TaxLiabilityGroups.NonPayrollWithholding => S["Deposit {0} withholding from other payments: {1}", period.Jurisdiction, amount],
            _ when period.Agency is not null => S["Pay {0}: {1}", period.AgencyName, amount],
            _ => S["Deposit {0} withholding: {1}", period.Jurisdiction, amount],
        };
    }

    private DateOnly DueDate(IPayrollFilingForm form, DateOnly last, IReadOnlyList<TaxAgency> agencies)
    {
        var month = new DateOnly(last.Year, last.Month, 1).AddMonths(form.DueMonths.Value);
        var end = month.AddMonths(1).AddDays(-1);
        var due = form.DueDay is { } day && day < end.Day ? month.AddDays(day - 1) : end;
        var agency = agencies
            .FirstOrDefault(agency => agency.Code is null && string.Equals(agency.Jurisdiction, form.Jurisdiction, StringComparison.OrdinalIgnoreCase));

        while (agency?.MovesToWorkingDay == true && !_calendar.IsWorkingDay(agency, due))
        {
            due = due.AddDays(1);
        }

        return due;
    }
}
