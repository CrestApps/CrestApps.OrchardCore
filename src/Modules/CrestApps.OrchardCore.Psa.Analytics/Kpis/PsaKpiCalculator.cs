using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Currencies;

namespace CrestApps.OrchardCore.Psa.Analytics.Kpis;

/// <summary>
/// Computes the KPIs of the PSA (plan section 19) from records joined across the blocks. Percents and ratios are
/// rounded to 2 places, halves away from zero; a zero denominator gives <see langword="null"/>; money is computed
/// exactly and rounded once; medians and percentiles take the nearest rank; an instant belongs to the local day of the
/// site's time zone.
/// </summary>
public sealed class PsaKpiCalculator
{
    /// <summary>The source kind of an invoice line or billable item made from a time entry.</summary>
    public const string TimeEntrySource = "TimeEntry";

    private readonly PsaKpiData _data;
    private readonly TimeZoneInfo _timeZone;
    private readonly Dictionary<string, KpiStage> _stages;
    private readonly Dictionary<string, KpiStaff> _staff;

    /// <summary>
    /// Initializes a new instance of the <see cref="PsaKpiCalculator"/> class.
    /// </summary>
    /// <param name="data">The joined records.</param>
    /// <param name="timeZone">The site's time zone, which decides the local day of an instant.</param>
    public PsaKpiCalculator(PsaKpiData data, TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(timeZone);

        _data = data;
        _timeZone = timeZone;
        _stages = data.Stages.GroupBy(stage => stage.Id, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        _staff = data.Staff.GroupBy(staff => staff.Id, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
    }

    /// <summary>
    /// Gets the currency of the amounts.
    /// </summary>
    public string Currency => _data.Currency;

    /// <summary>
    /// Gets what the KPIs leave out: data sets that couldn't be read or were cut off, and amounts with no exchange rate.
    /// </summary>
    public IReadOnlyList<KpiDataIssue> Issues => _data.Issues;

    /// <summary>
    /// Finds an agreement by ID; <see langword="null"/> when none is loaded.
    /// </summary>
    public KpiAgreement FindAgreement(string id)
        => id is null ? null : _data.Agreements.FirstOrDefault(agreement => agreement.Id == id);

    /// <summary>
    /// Gets the projects.
    /// </summary>
    public IReadOnlyList<KpiProject> Projects => _data.Projects;

    /// <summary>
    /// Gets the agreements.
    /// </summary>
    public IReadOnlyList<KpiAgreement> Agreements => _data.Agreements;

    /// <summary>
    /// Rounds a ratio, percent or count to 2 places, halves away from zero. Money goes through <see cref="Money"/>.
    /// </summary>
    public static decimal Round(decimal value)
        => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Rounds an amount of the reporting currency to its minor unit (none for yen, three decimals for dinars), halves away
    /// from zero.
    /// </summary>
    public decimal Money(decimal value)
        => CurrencyScale.Round(value, _data.Currency);

    /// <summary>
    /// The percent of a numerator over a denominator, rounded; <see langword="null"/> on a zero denominator.
    /// </summary>
    public static decimal? Percent(decimal numerator, decimal denominator)
        => denominator == 0 ? null : Round(100m * numerator / denominator);

    /// <summary>
    /// The value at the nearest rank of a percentile: sorted ascending, the value at <c>ceil(p × N ÷ 100)</c>.
    /// </summary>
    public static long? NearestRank(IReadOnlyCollection<long> values, int percentile)
    {
        if (values.Count == 0)
        {
            return null;
        }

        var sorted = values.Order().ToArray();
        var rank = (int)Math.Ceiling(percentile * sorted.Length / 100m);

        return sorted[Math.Clamp(rank, 1, sorted.Length) - 1];
    }

    /// <summary>
    /// Utilization of minutes in the stages that count toward it over capacity minutes.
    /// </summary>
    public static decimal? Utilization(long utilizationMinutes, long capacityMinutes)
        => Percent(utilizationMinutes, capacityMinutes);

    /// <summary>
    /// The local day of an instant.
    /// </summary>
    public DateOnly LocalDay(DateTime utc)
        => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _timeZone));

    /// <summary>
    /// Utilization per person and in total: approved minutes in stages that count toward utilization over capacity.
    /// </summary>
    public UtilizationResult Utilization(KpiPeriod period)
    {
        var rows = _data.Staff
            .Select(staff =>
            {
                var minutes = _data.TimeEntries
                    .Where(entry => entry.Staff == staff.Id && period.Contains(entry.Date) && Stage(entry.Stage)?.CountsTowardUtilization == true)
                    .Sum(entry => entry.Minutes);

                return new UtilizationRow(staff.Id, minutes, staff.CapacityMinutes, Percent(minutes, staff.CapacityMinutes));
            })
            .ToList();
        var used = rows.Sum(row => row.UtilizationMinutes);
        var capacity = rows.Sum(row => row.CapacityMinutes);

        return new UtilizationResult(rows, new UtilizationRow(null, used, capacity, Percent(used, capacity)));
    }

    /// <summary>
    /// Service-level attainment per metric and priority: timers completed in the period within target over timers
    /// completed in the period. Running timers are left out.
    /// </summary>
    public IReadOnlyList<SlaAttainmentRow> SlaAttainment(KpiPeriod period)
        => [.. CompletedTimers(period)
            .GroupBy(item => (item.Timer.Metric, item.Ticket.Priority))
            .OrderBy(group => group.Key.Metric, StringComparer.Ordinal)
            .ThenBy(group => group.Key.Priority, StringComparer.Ordinal)
            .Select(group =>
            {
                var completed = group.Count();
                var met = group.Count(item => item.Timer.ElapsedSeconds <= item.Timer.TargetSeconds);

                return new SlaAttainmentRow(group.Key.Metric, group.Key.Priority, completed, met, Percent(met, completed));
            })];

    /// <summary>
    /// The median and 90th percentile of the elapsed seconds of the timers of a metric completed in the period.
    /// </summary>
    public TimeDistribution Times(KpiPeriod period, string metric)
    {
        var values = CompletedTimers(period)
            .Where(item => item.Timer.Metric == metric)
            .Select(item => item.Timer.ElapsedSeconds)
            .ToList();

        return new TimeDistribution(values.Count, NearestRank(values, 50), NearestRank(values, 90));
    }

    /// <summary>
    /// First response and resolution times.
    /// </summary>
    public ResponseResolutionResult ResponseAndResolutionTimes(KpiPeriod period)
        => new(Times(period, "FirstResponse"), Times(period, "Resolution"));

    /// <summary>
    /// The open tickets at the as-of day by age since their local creation day: 0-1, 2-7, 8-30 and 31+ days.
    /// </summary>
    public BacklogAgingResult BacklogAging(DateOnly asOf)
    {
        var ages = _data.Tickets
            .Where(ticket => ticket.Status == KpiTicket.Open)
            .Select(ticket => asOf.DayNumber - LocalDay(ticket.CreatedUtc).DayNumber)
            .ToList();

        return new BacklogAgingResult(ages.Count,
        [
            new KpiBucket("0-1", ages.Count(age => age <= 1), 0),
            new KpiBucket("2-7", ages.Count(age => age >= 2 && age <= 7), 0),
            new KpiBucket("8-30", ages.Count(age => age >= 8 && age <= 30), 0),
            new KpiBucket("31+", ages.Count(age => age >= 31), 0),
        ]);
    }

    /// <summary>
    /// First-contact resolution: tickets first solved in the period with one agent reply and no reopen.
    /// </summary>
    public KpiRatio FirstContactResolution(KpiPeriod period)
    {
        var solved = SolvedIn(period);
        var resolved = solved.Count(ticket => ticket.AgentRepliesBeforeFirstSolve == 1 && ticket.ReopenCount == 0);

        return new KpiRatio(resolved, solved.Count, Percent(resolved, solved.Count));
    }

    /// <summary>
    /// CSAT over the tickets first solved in the period that were sent a survey.
    /// </summary>
    public CsatResult Csat(KpiPeriod period)
    {
        var surveyed = SolvedIn(period).Where(ticket => ticket.SurveySent).ToList();
        var ratings = surveyed.Where(ticket => ticket.Rating.HasValue).Select(ticket => (decimal)ticket.Rating.Value).ToList();

        return new CsatResult(
            surveyed.Count,
            ratings.Count,
            ratings.Count == 0 ? null : Round(ratings.Sum() / ratings.Count),
            Percent(ratings.Count, surveyed.Count));
    }

    /// <summary>
    /// The tickets first solved in the period that were reopened.
    /// </summary>
    public KpiRatio ReopenRate(KpiPeriod period)
    {
        var solved = SolvedIn(period);
        var reopened = solved.Count(ticket => ticket.ReopenCount >= 1);

        return new KpiRatio(reopened, solved.Count, Percent(reopened, solved.Count));
    }

    /// <summary>
    /// Billable realization: what was invoiced, from the period start to the as-of day, for the period's billable time
    /// over that time at the standard rate of each person's work role.
    /// </summary>
    public RealizationResult BillableRealization(KpiPeriod period, DateOnly asOf)
    {
        var entries = _data.TimeEntries
            .Where(entry => period.Contains(entry.Date) && Stage(entry.Stage)?.Billable == true)
            .ToList();
        var sources = entries.Select(entry => Source(TimeEntrySource, entry.Id)).ToHashSet(StringComparer.Ordinal);
        var standard = entries.Sum(entry => entry.Minutes / 60m * StandardRate(entry.Staff));
        var billed = _data.Invoices
            .Where(invoice => invoice.IssueDate >= period.Start && invoice.IssueDate <= asOf)
            .SelectMany(invoice => invoice.Lines)
            .Where(line => line.Source is not null && sources.Contains(line.Source))
            .Sum(line => line.Amount);

        return new RealizationResult(entries.Sum(entry => entry.Minutes), Money(standard), Money(billed), Percent(billed, standard));
    }

    /// <summary>
    /// The revenue, time, costs, effective hourly rate and margin of each agreement in the period, computed by the
    /// Agreements block's <see cref="AgreementProfitabilityCalculator"/> from the invoice lines, time, expenses and parts
    /// charged to it, all in <see cref="Currency"/>.
    /// </summary>
    public IReadOnlyList<AgreementEconomics> AgreementEconomics(KpiPeriod period)
        => [.. _data.Agreements.Select(agreement =>
        {
            var input = new AgreementProfitabilityInput
            {
                Currency = _data.Currency,
                PeriodStart = period.Start,
                PeriodEnd = period.End,
            };

            foreach (var invoice in _data.Invoices)
            {
                foreach (var line in invoice.Lines.Where(line => line.Agreement == agreement.Id))
                {
                    input.Revenue.Add(new ProfitabilityRevenue(SourceKind(line.Source), invoice.IssueDate, line.Amount, _data.Currency, true));
                }
            }

            foreach (var entry in _data.TimeEntries.Where(entry => entry.Agreement == agreement.Id))
            {
                input.Time.Add(new ProfitabilityTime(entry.Date, entry.Minutes, _staff.GetValueOrDefault(entry.Staff)?.CostRate ?? 0, _data.Currency));
            }

            foreach (var cost in _data.Expenses.Where(cost => cost.Agreement == agreement.Id))
            {
                input.Expenses.Add(new ProfitabilityExpense(cost.Date, cost.Amount, _data.Currency));
            }

            foreach (var cost in _data.Parts.Where(cost => cost.Agreement == agreement.Id))
            {
                input.Parts.Add(new ProfitabilityPart(cost.Date, 1, cost.Amount, _data.Currency));
            }

            var result = AgreementProfitabilityCalculator.Calculate(input);

            return new AgreementEconomics(
                agreement.Id,
                result.Revenue,
                (long)Math.Round(result.Minutes),
                result.EffectiveHourlyRate,
                result.TimeCost,
                result.ExpenseCost,
                result.PartsCost,
                result.GrossProfit,
                result.MarginPercent);
        })];

    /// <summary>
    /// Entitlement consumption of an agreement from the period start to the as-of day, and the day its minutes are
    /// forecast to run out at the burn so far.
    /// </summary>
    public EntitlementConsumptionResult EntitlementConsumption(string agreementId, KpiPeriod period, DateOnly asOf)
    {
        var agreement = _data.Agreements.FirstOrDefault(candidate => candidate.Id == agreementId);
        var granted = agreement?.EntitlementMinutesPerMonth ?? 0;
        var used = _data.TimeEntries
            .Where(entry => entry.Agreement == agreementId && entry.Date >= period.Start && entry.Date <= asOf && Stage(entry.Stage)?.Billable == true)
            .Sum(entry => entry.Minutes);
        var elapsed = asOf.DayNumber - period.Start.DayNumber + 1;
        DateOnly? exhaustion = null;

        if (used > 0 && elapsed > 0)
        {
            var burn = (decimal)used / elapsed;

            exhaustion = asOf.AddDays((int)Math.Ceiling((granted - used) / burn));
        }

        return new EntitlementConsumptionResult(agreementId, granted, used, Percent(used, granted), elapsed, exhaustion);
    }

    /// <summary>
    /// Monthly recurring revenue at the first and last day of the period, what started and what was cancelled in it,
    /// annual recurring revenue and churn.
    /// </summary>
    public RecurringRevenueResult RecurringRevenue(KpiPeriod period)
    {
        var start = Mrr(period.Start);
        var end = Mrr(period.End);
        // A renewal replaces the agreement it renews: it is neither new revenue nor churn.
        var added = _data.Agreements
            .Where(agreement => !agreement.IsRenewal && agreement.Start > period.Start && agreement.Start <= period.End)
            .Sum(Monthly);
        var churned = _data.Agreements
            .Where(agreement => !agreement.EndedByRenewal && IsActive(agreement, period.Start) && agreement.CancelledOn is { } cancelled && period.Contains(cancelled))
            .Sum(Monthly);

        return new RecurringRevenueResult(Money(start), Money(added), Money(churned), Money(end), Money(end * 12), Percent(churned, start));
    }

    /// <summary>
    /// Earned value, estimate at completion and margins of a project at the as-of day.
    /// </summary>
    public ProjectEconomicsResult ProjectEconomics(string projectId, DateOnly asOf)
    {
        var project = _data.Projects.FirstOrDefault(candidate => candidate.Id == projectId)
            ?? new KpiProject(projectId, null, null, asOf, 0, 0, 0, 0);
        var labor = _data.TimeEntries
            .Where(entry => entry.Project == projectId && entry.Date <= asOf)
            .Sum(entry => entry.Minutes / 60m * (_staff.GetValueOrDefault(entry.Staff)?.CostRate ?? 0));
        var expenses = _data.Expenses.Where(cost => cost.Project == projectId && cost.Date <= asOf).Sum(cost => cost.Amount);
        var actual = labor + expenses;
        var earned = project.BudgetCost * project.PercentComplete / 100m;
        var planned = project.BudgetCost * project.BaselinePlannedPercent / 100m;
        decimal? cpi = actual == 0 ? null : earned / actual;
        decimal? spi = planned == 0 ? null : earned / planned;
        decimal? eac = cpi is null or 0 ? null : project.BudgetCost / cpi.Value;
        decimal? margin = eac is null ? null : project.ContractValue - eac.Value;
        var billed = _data.Invoices
            .Where(invoice => invoice.IssueDate <= asOf)
            .SelectMany(invoice => invoice.Lines)
            .Where(line => line.Project == projectId)
            .Sum(line => line.Amount);

        return new ProjectEconomicsResult(
            projectId,
            Money(project.BudgetCost),
            Money(actual),
            Money(earned),
            Money(planned),
            cpi is null ? null : Round(cpi.Value),
            spi is null ? null : Round(spi.Value),
            eac is null ? null : Money(eac.Value),
            eac is null ? null : Money(eac.Value - actual),
            eac is null ? null : Money(project.BudgetCost - eac.Value),
            Money(project.ContractValue),
            margin is null ? null : Money(margin.Value),
            margin is null ? null : Percent(margin.Value, project.ContractValue),
            Money(billed),
            Money(billed - actual));
    }

    /// <summary>
    /// Approved billable items not on an invoice at the as-of day, by age since approval: 0-30, 31-60, 61-90, 91+.
    /// </summary>
    public UnbilledWipResult UnbilledWip(DateOnly asOf)
    {
        var items = _data.BillableItems
            .Where(item => item.ApprovedDate <= asOf && string.IsNullOrEmpty(item.Invoice))
            .Select(item => (Age: asOf.DayNumber - item.ApprovedDate.DayNumber, item.Amount))
            .ToList();

        return new UnbilledWipResult(Money(items.Sum(item => item.Amount)), items.Count, AgeBuckets(items, includeCurrent: false));
    }

    /// <summary>
    /// Days sales outstanding (receivables over the period's credit sales times its days) and the receivables by days
    /// past their due day.
    /// </summary>
    public DsoResult Dso(KpiPeriod period, DateOnly asOf)
    {
        var open = _data.Invoices
            .Where(invoice => invoice.IssueDate <= asOf)
            .Select(invoice => (Age: asOf.DayNumber - invoice.DueDate.DayNumber, Amount: invoice.Lines.Sum(line => line.Amount) - invoice.Payments.Where(payment => payment.Date <= asOf).Sum(payment => payment.Amount)))
            .Where(invoice => invoice.Amount != 0)
            .ToList();
        var receivables = open.Sum(invoice => invoice.Amount);
        var sales = _data.Invoices.Where(invoice => period.Contains(invoice.IssueDate)).Sum(invoice => invoice.Lines.Sum(line => line.Amount));

        return new DsoResult(
            Money(receivables),
            Money(sales),
            period.Days,
            sales == 0 ? null : Round(receivables / sales * period.Days),
            AgeBuckets(open, includeCurrent: true));
    }

    /// <summary>
    /// The time approvals whose period ends in the reporting period that were submitted by their due day.
    /// </summary>
    public TimeApprovalComplianceResult TimeApprovalCompliance(KpiPeriod period)
    {
        var expected = _data.TimeApprovals.Where(approval => period.Contains(approval.PeriodEnd)).ToList();
        var onTime = expected.Count(approval => approval.SubmittedDate is { } submitted && submitted <= approval.DueDate);
        var late = expected.Count(approval => approval.SubmittedDate is { } submitted && submitted > approval.DueDate);

        return new TimeApprovalComplianceResult(expected.Count, onTime, late, expected.Count - onTime - late, Percent(onTime, expected.Count));
    }

    /// <summary>
    /// The changes implemented in the period that weren't backed out.
    /// </summary>
    public KpiRatio ChangeSuccessRate(KpiPeriod period)
    {
        var implemented = _data.Changes.Where(change => change.ImplementedOn is { } day && period.Contains(day)).ToList();
        var succeeded = implemented.Count(change => !change.BackedOut);

        return new KpiRatio(succeeded, implemented.Count, Percent(succeeded, implemented.Count));
    }

    /// <summary>
    /// The work orders completed in the period with exactly one visit that wasn't cancelled.
    /// </summary>
    public KpiRatio FirstTimeFixRate(KpiPeriod period)
    {
        var completed = _data.WorkOrders.Where(order => order.CompletedDate is { } day && period.Contains(day)).ToList();
        var fixedFirst = completed.Count(order => order.Visits.Count(visit => visit.Status != KpiVisit.Cancelled) == 1);

        return new KpiRatio(fixedFirst, completed.Count, Percent(fixedFirst, completed.Count));
    }

    /// <summary>
    /// The health score of each account: the weighted average of the signals it has; <see langword="null"/> with none.
    /// </summary>
    public IReadOnlyList<AccountHealthRow> AccountHealth(IReadOnlyDictionary<string, decimal> weights)
    {
        ArgumentNullException.ThrowIfNull(weights);

        return [.. _data.AccountSignals.Select(account =>
        {
            var present = account.Signals
                .Where(signal => weights.TryGetValue(signal.Key, out var weight) && weight > 0)
                .Select(signal => (Weight: weights[signal.Key], signal.Value))
                .ToList();
            var total = present.Sum(signal => signal.Weight);

            return new AccountHealthRow(account.Account, total == 0 ? null : Round(present.Sum(signal => signal.Weight * signal.Value) / total));
        })];
    }

    /// <summary>
    /// Builds the source of a line or item made from a record: <c>Kind:Id</c>.
    /// </summary>
    public static string Source(string kind, string id)
        => $"{kind}:{id}";

    // The kind of an invoice line's source (Kind:Id), such as TimeEntry; Other for a line no source explains.
    private static string SourceKind(string source)
        => string.IsNullOrEmpty(source) ? "Other" : source.Split(':', 2)[0];

    private List<KpiBucket> AgeBuckets(IReadOnlyCollection<(int Age, decimal Amount)> items, bool includeCurrent)
    {
        var buckets = new List<KpiBucket>();

        if (includeCurrent)
        {
            buckets.Add(Bucket("current", items.Where(item => item.Age <= 0)));
            buckets.Add(Bucket("1-30", items.Where(item => item.Age >= 1 && item.Age <= 30)));
        }
        else
        {
            buckets.Add(Bucket("0-30", items.Where(item => item.Age <= 30)));
        }

        buckets.Add(Bucket("31-60", items.Where(item => item.Age >= 31 && item.Age <= 60)));
        buckets.Add(Bucket("61-90", items.Where(item => item.Age >= 61 && item.Age <= 90)));
        buckets.Add(Bucket("91+", items.Where(item => item.Age >= 91)));

        return buckets;
    }

    private KpiBucket Bucket(string name, IEnumerable<(int Age, decimal Amount)> items)
    {
        var list = items.ToList();

        return new KpiBucket(name, list.Count, Money(list.Sum(item => item.Amount)));
    }

    private static decimal Monthly(KpiAgreement agreement)
        => agreement.RecurringAmount is not { } amount
            ? 0
            : agreement.RecurringFrequency switch
            {
                KpiFrequency.Quarter => amount / 3m,
                KpiFrequency.Year => amount / 12m,
                _ => amount,
            };

    private static bool IsActive(KpiAgreement agreement, DateOnly day)
        => agreement.Start <= day && (agreement.CancelledOn is not { } cancelled || day < cancelled);

    private decimal Mrr(DateOnly day)
        => _data.Agreements.Where(agreement => IsActive(agreement, day)).Sum(Monthly);

    private KpiStage Stage(string id)
        => id is null ? null : _stages.GetValueOrDefault(id);

    private decimal StandardRate(string staffId)
        => _staff.GetValueOrDefault(staffId) is { WorkRole: { } role } && _data.StandardRates.TryGetValue(role, out var rate) ? rate : 0;

    private List<KpiTicket> SolvedIn(KpiPeriod period)
        => [.. _data.Tickets.Where(ticket => ticket.FirstSolvedUtc is { } solved && period.Contains(LocalDay(solved)))];

    private IEnumerable<(KpiTicket Ticket, KpiTimer Timer)> CompletedTimers(KpiPeriod period)
        => _data.Tickets.SelectMany(ticket => (ticket.Timers ?? [])
            .Where(timer => timer.CompletedUtc is { } completed && period.Contains(LocalDay(completed)))
            .Select(timer => (ticket, timer)));
}
