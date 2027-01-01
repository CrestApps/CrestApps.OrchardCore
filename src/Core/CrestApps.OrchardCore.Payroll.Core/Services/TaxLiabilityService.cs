using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Works out the tax liabilities of an employer: the tax lines (both sides) of its final statements, by the agency they
/// are paid to (<see cref="TaxAgency"/>) and group (withholding, unemployment), in the periods of the registration's
/// deposit schedule and the agency's rules, with the deposits recorded and the due date of each. A reversal counts with
/// its pay date, and a correction with the pay date it corrects. The federal taxes of farm workers, reported on Form 943,
/// have deposits of their own.
/// </summary>
public sealed class TaxLiabilityService : ITaxLiabilityService
{
    private readonly PayStatementStore _statements;
    private readonly IEmployerManager _employers;
    private readonly ITaxDepositManager _deposits;
    private readonly IPayProfileManager _profiles;
    private readonly IEnumerable<ITaxLiabilityContributor> _contributors;
    private readonly IIncomeTaxRuleManager _rules;
    private readonly TaxDepositCalendar _calendar;
    private readonly ILocalClock _localClock;
    private readonly IEnumerable<IEmployerTaxAgencyConfigurator> _configurators;
    private readonly ITaxAgencyManager _agencyManager;
    private List<TaxAgency> _agencies;

    /// <summary>Initializes a new instance of the <see cref="TaxLiabilityService"/> class.</summary>
    /// <param name="statements">The statements.</param>
    /// <param name="employers">The employers.</param>
    /// <param name="deposits">The deposits.</param>
    /// <param name="profiles">The pay profiles, for who is a farm worker.</param>
    /// <param name="contributors">What adds taxes no pay statement has a line for.</param>
    /// <param name="rules">The income tax rules, for the taxes of pay from before a list starts.</param>
    /// <param name="agencies">The agencies and their deposit rules.</param>
    /// <param name="calendar">The deposit calendar.</param>
    /// <param name="localClock">The site's clock, for its day.</param>
    /// <param name="configurators">What gives the agencies the rules an employer entered.</param>
    public TaxLiabilityService(
        PayStatementStore statements,
        IEmployerManager employers,
        ITaxDepositManager deposits,
        IPayProfileManager profiles,
        IEnumerable<ITaxLiabilityContributor> contributors,
        IIncomeTaxRuleManager rules,
        ITaxAgencyManager agencies,
        TaxDepositCalendar calendar,
        ILocalClock localClock,
        IEnumerable<IEmployerTaxAgencyConfigurator> configurators)
    {
        _statements = statements;
        _employers = employers;
        _deposits = deposits;
        _profiles = profiles;
        _contributors = contributors;
        _rules = rules;
        _calendar = calendar;
        _localClock = localClock;
        _configurators = configurators;
        _agencyManager = agencies;
    }

    /// <inheritdoc />
    public async Task<TaxLiabilityPeriod> FindAsync(string employerId, int year, string key, CancellationToken cancellationToken = default)
        => (await ListAsync(employerId, new DateOnly(year, 1, 1), new DateOnly(year, 12, 31), cancellationToken)).FirstOrDefault(period => period.Key == key);

    /// <inheritdoc />
    public async Task<IReadOnlyList<TaxLiabilityPeriod>> ListAsync(string employerId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var employer = await _employers.FindByIdAsync(employerId, cancellationToken);

        if (employer is null)
        {
            return [];
        }

        await ConfigureAsync(employer, cancellationToken);

        var taxes = new Dictionary<TaxAgency, List<TaxDepositDay>>();
        var codes = new Dictionary<string, (TaxAgency Agency, bool ByEmployer)>(StringComparer.Ordinal);
        var farmWorkers = await FarmWorkersAsync(employerId, cancellationToken);
        string currency = null;

        foreach (var statement in await _statements.ListByTaxDayAsync(employerId, from, to, cancellationToken))
        {
            foreach (var line in statement.Lines.Where(line => line.Type == PayLineType.Tax && !string.IsNullOrEmpty(line.Jurisdiction)))
            {
                // A tax another jurisdiction's agency collects is owed to that agency, with its own taxes.
                var agency = AgencyOf(line.TaxCode, string.IsNullOrEmpty(line.RemittedTo) ? line.Jurisdiction : line.RemittedTo, line.TaxCategory);
                var byEmployer = line.Payer == PayLinePayer.Employer;

                currency ??= statement.Currency;
                codes[PayAccumulators.TaxKey(line.TaxCode)] = (agency, byEmployer);
                AddDay(taxes, WorkersAgency(agency, farmWorkers.Contains(statement.StaffMemberId ?? string.Empty)), new TaxDepositDay(statement.PayDate, byEmployer ? 0 : line.Amount, byEmployer ? line.Amount : 0, statement.Currency));
            }
        }

        // A deposit rule looks at the pay before the first day: the quarter before, and the next-day deposits of the year
        // before.
        if (taxes.Keys.Any(NeedsEarlierPay))
        {
            await AddEarlierDaysAsync(taxes, codes, farmWorkers, employerId, new DateOnly(from.Year - 1, 1, 1), from.AddDays(-1), currency, withCorrections: true, cancellationToken);
        }

        await AddContributedAsync(taxes, employer, from, to, cancellationToken);

        return await PeriodsAsync(employer, taxes, from, to, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TaxLiabilityPeriod>> ListDueAsync(string employerId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var employer = await _employers.FindByIdAsync(employerId, cancellationToken);

        if (employer is null)
        {
            return [];
        }

        await ConfigureAsync(employer, cancellationToken);

        // A deposit is due within a year of the pay it is for, a small amount carried to the year's end included.
        var first = new DateOnly(from.Year - 1, 1, 1);
        var taxes = new Dictionary<TaxAgency, List<TaxDepositDay>>();

        await AddEarlierDaysAsync(taxes, new(StringComparer.Ordinal), await FarmWorkersAsync(employerId, cancellationToken), employerId, first, to, employer.Currency, withCorrections: true, cancellationToken);
        await AddContributedAsync(taxes, employer, first, to, cancellationToken);

        return [.. (await PeriodsAsync(employer, taxes, first, to, cancellationToken))
            .Where(period => period.Reason != TaxDueReason.NoDueDate && period.Balance > 0 && period.DueDate >= from && period.DueDate <= to)];
    }

    private async Task<IReadOnlyList<TaxLiabilityPeriod>> PeriodsAsync(Employer employer, Dictionary<TaxAgency, List<TaxDepositDay>> taxes, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
        var federal = FederalPeriods(employer, taxes, today);
        var periods = taxes
            .SelectMany(entry => TaxDepositCalculator.Calculate(_calendar, entry.Key, ScheduleOf(employer, entry.Key), entry.Value, today, federal))
            .Where(period => period.PeriodEnd >= from)
            .ToList();

        foreach (var period in periods)
        {
            period.EmployerId = employer.ItemId;
        }

        await ApplyDepositsAsync(periods, employer.ItemId, from, to, cancellationToken);

        return [.. periods.OrderBy(period => period.DueDate).ThenBy(period => period.Jurisdiction, StringComparer.Ordinal).ThenBy(period => period.PeriodStart)];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TaxLookbackSuggestion>> SuggestSchedulesAsync(string employerId, int year, CancellationToken cancellationToken = default)
    {
        var employer = await _employers.FindByIdAsync(employerId, cancellationToken);

        if (employer is null)
        {
            return [];
        }

        await ConfigureAsync(employer, cancellationToken);

        var codes = new Dictionary<string, (TaxAgency Agency, bool ByEmployer)>(StringComparer.Ordinal);
        var taxes = new Dictionary<TaxAgency, List<TaxDepositDay>>();
        var first = new DateOnly(year - 2, 1, 1);
        var last = new DateOnly(year - 1, 12, 31);

        await AddEarlierDaysAsync(taxes, codes, await FarmWorkersAsync(employerId, cancellationToken), employerId, first, last, employer.Currency, withCorrections: false, cancellationToken);

        var firstPayDate = await _statements.FirstPayDateAsync(employerId, DateOnly.MinValue, last, cancellationToken);
        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
        var result = new List<TaxLookbackSuggestion>();

        foreach (var agency in _agencies.Where(agency => agency.Lookback is not null && employer.Registrations.Any(registration => string.Equals(registration.Jurisdiction, agency.Jurisdiction, StringComparison.OrdinalIgnoreCase))))
        {
            var days = taxes.GetValueOrDefault(agency) ?? [];
            var (from, to) = agency.Lookback.Period == TaxLookbackPeriods.SecondPrecedingYear
                ? (first, new DateOnly(year - 2, 12, 31))
                : (new DateOnly(year - 2, 7, 1), new DateOnly(year - 1, 6, 30));
            var current = ScheduleOf(employer, agency);
            var counted = days.Where(day => day.Day >= from && day.Day <= to).ToList();
            var total = counted.Sum(day => day.Employee + day.Employer);

            if (agency.Lookback.MonthlyAverage && counted.Count > 0)
            {
                total = Math.Round(total / counted.Select(day => (day.Day.Year, day.Day.Month)).Distinct().Count(), 2, MidpointRounding.AwayFromZero);
            }

            // Nothing to say about a tax the employer never had, such as backup withholding.
            if (days.Count == 0 && agency.Group != TaxLiabilityGroups.Withholding)
            {
                continue;
            }

            var schedule = agency.Lookback.Bands.First(band => band.UpTo is null || total <= band.UpTo).Schedule;

            // A next-day deposit of the year before still decides.
            if (agency.ScheduleAfterNextDay is not null
                && TaxDepositCalculator.Calculate(_calendar, agency, current, days, today).Any(period => period.Reason == TaxDueReason.NextDay && period.PeriodEnd.Year == year - 1))
            {
                schedule = agency.ScheduleAfterNextDay;
            }

            result.Add(new TaxLookbackSuggestion(agency, year, from, to, total, firstPayDate, schedule, current));
        }

        return result;
    }

    // The taxes of pay of earlier days from the index, so no statement is read for them. A correction isn't part of them:
    // an agency looks back to the taxes as they were first reported.
    private async Task AddEarlierDaysAsync(
        Dictionary<TaxAgency, List<TaxDepositDay>> taxes,
        Dictionary<string, (TaxAgency Agency, bool ByEmployer)> codes,
        HashSet<string> farmWorkers,
        string employerId,
        DateOnly from,
        DateOnly to,
        string currency,
        bool withCorrections,
        CancellationToken cancellationToken)
    {
        foreach (var rule in await _rules.ListAsync(cancellationToken))
        {
            if (!string.IsNullOrEmpty(rule.TaxCode) && !string.IsNullOrEmpty(rule.Jurisdiction))
            {
                codes.TryAdd(PayAccumulators.TaxKey(rule.TaxCode), (AgencyOf(rule.TaxCode, string.IsNullOrEmpty(rule.CollectedBy) ? rule.Jurisdiction : rule.CollectedBy, rule.Category), rule.Payer == IncomeTaxPayer.Employer));

                if (rule.PayerValue == IncomeTaxPayerValueKinds.PaidShare)
                {
                    codes.TryAdd(PayAccumulators.TaxKey(IncomeTaxPayerValueKinds.PaidCode(rule.TaxCode)), (AgencyOf(rule.TaxCode, string.IsNullOrEmpty(rule.CollectedBy) ? rule.Jurisdiction : rule.CollectedBy, rule.Category), true));
                }
            }
        }

        var unit = 1m;

        for (var places = string.IsNullOrEmpty(currency) ? 2 : CurrencyScale.GetDecimalPlaces(currency); places > 0; places--)
        {
            unit /= 10;
        }

        foreach (var (day, key, jurisdiction, farmWorker, amountMinor) in await _statements.ListTaxAmountsAsync(employerId, from, to, withCorrections, farmWorkers, cancellationToken))
        {
            if (!codes.TryGetValue(key, out var tax))
            {
                if (string.IsNullOrEmpty(jurisdiction))
                {
                    continue;
                }

                // A tax no rule has, such as a tax engine's: owed where it was taxed.
                codes[key] = tax = (AgencyOf(null, jurisdiction, null), false);
            }

            var amount = amountMinor * unit;

            AddDay(taxes, WorkersAgency(tax.Agency, farmWorker), new TaxDepositDay(day, tax.ByEmployer ? 0 : amount, tax.ByEmployer ? amount : 0, currency));
        }
    }

    // Taxes with no line on a pay statement, such as the credit reduction of the federal unemployment tax.
    private async Task AddContributedAsync(Dictionary<TaxAgency, List<TaxDepositDay>> taxes, Employer employer, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        foreach (var contributor in _contributors)
        {
            foreach (var added in await contributor.ListAsync(employer, from, to, cancellationToken))
            {
                AddDay(taxes, AgencyFor(added.Jurisdiction, added.Group), new TaxDepositDay(added.Day, 0, added.Amount, employer.Currency));
            }
        }
    }

    private async Task ConfigureAsync(Employer employer, CancellationToken cancellationToken)
    {
        _agencies ??= [.. await _agencyManager.ListAsync(cancellationToken)];

        foreach (var configurator in _configurators)
        {
            configurator.Configure(employer, _agencies);
        }
    }

    private async Task<HashSet<string>> FarmWorkersAsync(string employerId, CancellationToken cancellationToken)
        => (await _profiles.ListByEmployersAsync([employerId], cancellationToken))
            .Where(profile => profile.FarmWorker && !string.IsNullOrEmpty(profile.StaffMemberId))
            .Select(profile => profile.StaffMemberId)
            .ToHashSet(StringComparer.Ordinal);

    // The federal taxes of farm workers are deposited apart: no deposit rule adds them to those of the others.
    private TaxAgency WorkersAgency(TaxAgency agency, bool farmWorker)
        => farmWorker && agency.Code is null && agency.Group == TaxLiabilityGroups.Withholding && string.Equals(agency.Jurisdiction, UnitedStatesTaxForms.Jurisdiction, StringComparison.OrdinalIgnoreCase)
            ? AgencyFor(agency.Jurisdiction, TaxLiabilityGroups.FarmWithholding)
            : agency;

    // The federal deposit period of a day, for a state whose deposits go with the federal ones.
    private Func<DateOnly, TaxLiabilityPeriod> FederalPeriods(Employer employer, Dictionary<TaxAgency, List<TaxDepositDay>> taxes, DateOnly today)
    {
        var entry = taxes.FirstOrDefault(entry => entry.Key.Jurisdiction == "US" && entry.Key.Group == TaxLiabilityGroups.Withholding && entry.Key.Code is null);

        if (entry.Key is null)
        {
            return null;
        }

        var periods = TaxDepositCalculator.Calculate(_calendar, entry.Key, ScheduleOf(employer, entry.Key), entry.Value, today);

        return day => periods.FirstOrDefault(period => period.PeriodStart <= day && period.PeriodEnd >= day);
    }

    private async Task ApplyDepositsAsync(List<TaxLiabilityPeriod> periods, string employerId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        foreach (var deposit in await _deposits.ListAsync(employerId, from, to.AddYears(1), cancellationToken))
        {
            var owed = periods
                .Where(period => string.Equals(period.Jurisdiction, deposit.Jurisdiction, StringComparison.OrdinalIgnoreCase)
                    && period.Group == deposit.Group
                    && string.Equals(period.Agency ?? string.Empty, deposit.Agency ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                .ToList();

            // The period it names, or the one its first day is in when the periods were cut since.
            var match = owed.Find(period => period.PeriodStart == deposit.PeriodStart)
                ?? owed.Find(period => period.PeriodStart <= deposit.PeriodStart && period.PeriodEnd >= deposit.PeriodStart);

            if (match is not null)
            {
                match.Deposited += deposit.Amount;
            }
        }
    }

    // The agency a tax is paid to: the one that names its code, or its jurisdiction's agency for its group.
    private TaxAgency AgencyOf(string taxCode, string jurisdiction, string category)
    {
        // What the employer paid of an employee's tax in their place goes where the tax goes.
        taxCode = IncomeTaxPayerValueKinds.TaxCodeOf(taxCode);

        var named = string.IsNullOrEmpty(taxCode) ? null : _agencies.Find(agency => agency.TaxCodes.Contains(taxCode, StringComparer.OrdinalIgnoreCase));

        if (named is not null)
        {
            return named;
        }

        var group = category switch
        {
            IncomeTaxCategories.Unemployment => TaxLiabilityGroups.Unemployment,

            // Withheld from a contractor's payments: not a payroll tax, deposited and filed on its own.
            IncomeTaxCategories.ContractorWithholding => TaxLiabilityGroups.NonPayrollWithholding,
            _ => TaxLiabilityGroups.Withholding,
        };

        return AgencyFor(jurisdiction, group);
    }

    private TaxAgency AgencyFor(string jurisdiction, string group)
    {
        var agency = _agencies.Find(agency => agency.Code is null && agency.Group == group && string.Equals(agency.Jurisdiction, jurisdiction, StringComparison.OrdinalIgnoreCase));

        if (agency is null)
        {
            agency = new TaxAgency { Jurisdiction = jurisdiction, Group = group };
            _agencies.Add(agency);
        }

        return agency;
    }

    /// <summary>
    /// Gets the schedule an employer deposits an agency's taxes on: the one on its registration, or the agency's usual one.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <param name="agency">The agency.</param>
    /// <returns>The schedule.</returns>
    internal static string ScheduleOf(Employer employer, TaxAgency agency)
    {
        // Unemployment taxes are by quarter whatever the withholding is.
        if (agency.Group == TaxLiabilityGroups.Unemployment)
        {
            return agency.DefaultSchedule ?? DepositSchedules.Quarterly;
        }

        // The income tax registration's, before one that names no taxes and one of other taxes. An unemployment account's
        // says nothing about withholding.
        var registration = employer.Registrations
            .Where(registration => string.Equals(registration.Jurisdiction, agency.Jurisdiction, StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrEmpty(registration.DepositFrequency)
                && (agency.Code is null ? !IsOnlyOf(registration, IncomeTaxCategories.Unemployment) : IsOf(registration, agency)))
            .OrderBy(registration => (registration.Categories ?? []).Contains(IncomeTaxCategories.IncomeTax, StringComparer.OrdinalIgnoreCase) ? 0 : registration.Categories is not { Count: > 0 } ? 1 : 2)
            .FirstOrDefault();

        return registration?.DepositFrequency ?? agency.DefaultSchedule ?? DepositSchedules.Monthly;
    }

    private static bool IsOnlyOf(EmployerTaxRegistration registration, string category)
        => registration.Categories is { Count: > 0 } categories && categories.All(candidate => string.Equals(candidate, category, StringComparison.OrdinalIgnoreCase));

    private static bool IsOf(EmployerTaxRegistration registration, TaxAgency agency)
        => string.Equals(registration.Agency, agency.Code, StringComparison.OrdinalIgnoreCase)
            || string.Equals(registration.Agency, agency.Name, StringComparison.OrdinalIgnoreCase);

    private static bool NeedsEarlierPay(TaxAgency agency)
        => agency.ScheduleAfterNextDay is not null || agency.WithReturnBelow is not null;

    private static void AddDay(Dictionary<TaxAgency, List<TaxDepositDay>> taxes, TaxAgency agency, TaxDepositDay day)
    {
        if (!taxes.TryGetValue(agency, out var days))
        {
            taxes[agency] = days = [];
        }

        days.Add(day);
    }

    /// <summary>
    /// Gets the liability period of a pay date under a deposit schedule, and its due date: monthly by the 15th of the
    /// next month; semi-weekly, Wednesday to Friday by the next Wednesday and Saturday to Tuesday by the next Friday;
    /// quarterly by the last day of the month after the quarter, or by its 15th (Canada); twice a month by the 25th and
    /// the next 10th; four or eight times a month by the third working day after each part; weekly by the next Wednesday;
    /// yearly by the last day of January. Due dates are not moved off weekends and holidays, but working days skip
    /// weekends. An agency whose dates differ says so (<see cref="TaxAgency"/>, <see cref="TaxDepositCalendar"/>).
    /// </summary>
    /// <param name="schedule">The schedule.</param>
    /// <param name="payDate">The pay date.</param>
    /// <returns>The period and its due date.</returns>
    public static (DateOnly Start, DateOnly End, DateOnly Due) Period(string schedule, DateOnly payDate)
    {
        switch (schedule)
        {
            case DepositSchedules.SemiWeekly:
                {
                    // Wednesday to Friday, or Saturday to Tuesday.
                    var offset = ((int)payDate.DayOfWeek - (int)DayOfWeek.Wednesday + 7) % 7;
                    var midweek = offset <= 2;
                    var start = midweek ? payDate.AddDays(-offset) : payDate.AddDays(-(offset - 3));
                    var end = midweek ? start.AddDays(2) : start.AddDays(3);
                    var due = midweek ? end.AddDays(5) : end.AddDays(3);

                    return (start, end, due);
                }

            case DepositSchedules.Quarterly:
                {
                    var first = new DateOnly(payDate.Year, (((payDate.Month - 1) / 3) * 3) + 1, 1);
                    var last = first.AddMonths(3).AddDays(-1);

                    return (first, last, first.AddMonths(4).AddDays(-1));
                }

            case DepositSchedules.QuarterlyMidMonth:
                {
                    var first = new DateOnly(payDate.Year, (((payDate.Month - 1) / 3) * 3) + 1, 1);

                    return (first, first.AddMonths(3).AddDays(-1), first.AddMonths(3).AddDays(14));
                }

            case DepositSchedules.TwiceMonthly:
                {
                    var first = new DateOnly(payDate.Year, payDate.Month, 1);

                    return payDate.Day <= 15
                        ? (first, first.AddDays(14), first.AddDays(24))
                        : (first.AddDays(15), first.AddMonths(1).AddDays(-1), first.AddMonths(1).AddDays(9));
                }

            case DepositSchedules.FourTimesMonthly:
                return MonthPart(payDate, [7, 14, 21]);

            case DepositSchedules.Weekly:
                {
                    // Saturday to Friday, by the next Wednesday.
                    var end = payDate.AddDays(((int)DayOfWeek.Friday - (int)payDate.DayOfWeek + 7) % 7);

                    return (end.AddDays(-6), end, end.AddDays(5));
                }

            case DepositSchedules.EarlyMonthly:
                {
                    var first = new DateOnly(payDate.Year, payDate.Month, 1);
                    var last = first.AddMonths(1).AddDays(-1);

                    return (first, last, last.AddDays(20));
                }

            case DepositSchedules.EighthMonthly:
                return MonthPart(payDate, [3, 7, 11, 15, 19, 22, 25]);

            case DepositSchedules.Federal:
                return Period(DepositSchedules.SemiWeekly, payDate);

            case DepositSchedules.WithinThreeDays:
            case DepositSchedules.WithinFiveDays:
                return Period(DepositSchedules.Quarterly, payDate);

            case DepositSchedules.Annual:
                return (new DateOnly(payDate.Year, 1, 1), new DateOnly(payDate.Year, 12, 31), new DateOnly(payDate.Year + 1, 1, 31));

            default:
                {
                    var first = new DateOnly(payDate.Year, payDate.Month, 1);

                    return (first, first.AddMonths(1).AddDays(-1), first.AddMonths(1).AddDays(14));
                }
        }
    }

    // A part of the month, due the third working day after it.
    private static (DateOnly Start, DateOnly End, DateOnly Due) MonthPart(DateOnly payDate, int[] ends)
    {
        var (start, end, _) = TaxDepositCalendar.PartOf(payDate, ends);
        var due = end;

        for (var days = 0; days < 3;)
        {
            due = due.AddDays(1);

            if (due.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                days++;
            }
        }

        return (start, end, due);
    }
}
