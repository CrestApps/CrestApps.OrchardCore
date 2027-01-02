using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.ExchangeRates.Services;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.DataSources;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Services;

/// <summary>
/// Reads the records of the professional services KPIs from the data sets the blocks publish, as the person the KPIs are for, and joins
/// them by ID: a person sees KPIs only over the records they may see, because every data set applies its own scope.
/// Configuration that no data set publishes (Time Tracker stages, rates) and the profitability of agreements come from
/// the owning block's services.
/// A data source that isn't enabled leaves its records out. Money is converted to one reporting currency; what can't be
/// read, was cut off or has no exchange rate is recorded in <see cref="ProfessionalServicesKpiData.Issues"/> so the reports say so.
/// </summary>
public sealed class ProfessionalServicesKpiDataLoader
{
    // The data set Service Levels publishes its timers in, and the kind of its records that are tickets.
    private const string ServiceLevelsSource = "ServiceLevels";
    private const string ServiceLevelTimersDataSet = "ServiceLevelTimers";
    private const string TicketSubjectKind = "Ticket";

    // What an issue calls the profitability of agreements, which is a service of the block and not a data set.
    internal const string AgreementProfitabilityName = "AgreementProfitability";

    // The most days the CapacityDays data set gives for one read.
    private const int CapacityDaysPerRead = 92;

    private readonly IDataSourceManager _dataSources;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    public ProfessionalServicesKpiDataLoader(IDataSourceManager dataSources, IServiceProvider serviceProvider, ILogger<ProfessionalServicesKpiDataLoader> logger)
    {
        _dataSources = dataSources;
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    /// <summary>
    /// Loads the records of a period as a person.
    /// </summary>
    /// <param name="user">The person the KPIs are for.</param>
    /// <param name="period">The period.</param>
    /// <param name="timeZone">The site's time zone.</param>
    /// <param name="currency">The reporting currency; <see langword="null"/> takes the currency most invoices, billable
    /// items and recurring lines are in.</param>
    /// <param name="options">What to load beside the records every KPI needs; <see langword="null"/> for nothing more.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task<ProfessionalServicesKpiData> LoadAsync(ClaimsPrincipal user, KpiPeriod period, TimeZoneInfo timeZone, string currency, KpiLoadOptions options, CancellationToken cancellationToken = default)
    {
        var data = new ProfessionalServicesKpiData();
        DateOnly Local(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), timeZone));
        Task<IReadOnlyList<KpiRow>> Read(string source, string dataSet, params DataCondition[] conditions)
            => ReadAsync(data, source, dataSet, user, conditions, cancellationToken);

        // The money data sets first, so the reporting currency is known before any amount is converted.
        var invoices = await Read("Invoicing", "Invoices");
        var billingItems = await Read("Invoicing", "BillingReviewItems");
        var recurringLines = await Read("Agreements", "AgreementRecurringLines");

        data.Currency = string.IsNullOrEmpty(currency) ? MostUsedCurrency(invoices, billingItems, recurringLines) : currency;

        var money = new MoneyConverter(data, _serviceProvider.GetService<IExchangeRateService>());

        await LoadStagesAsync(data, cancellationToken);

        // Time: the approved entries, and the approvals expected of people.
        // The entries, the largest data set, are read once: the work roles of people come from the same rows.
        var timeEntries = await Read("TimeApproval", "TimeEntries");

        foreach (var row in timeEntries)
        {
            if (row.Utc("StartUtc") is not { } start || row.Text("ApprovalState") is not ("Approved" or "Posted"))
            {
                continue;
            }

            data.TimeEntries.Add(new KpiTimeEntry(row.Text("EntryId"), row.Text("UserId"), Local(start), row.Text("StageId"), row.Long("Minutes")));
        }

        foreach (var row in await Read("TimeApproval", "TimeApprovalCompliance"))
        {
            if (row.Date("PeriodStart") is not { } start || row.Date("PeriodEnd") is not { } end)
            {
                continue;
            }

            // The data set owns the due day (the day after the period's last day), the same rule as its Submitted late
            // column, so the KPI and the report never disagree.
            if (row.Date("DueDate") is not { } due)
            {
                continue;
            }

            data.TimeApprovals.Add(new KpiTimeApproval(row.Text("UserId"), start, end, due, row.Utc("SubmittedUtc") is { } submitted ? Local(submitted) : null));
        }

        await LoadStaffAsync(data, user, period, timeEntries, cancellationToken);
        await LoadTicketsAsync(data, user, cancellationToken);
        await LoadAgreementsAsync(data, user, period, recurringLines, money, Local, cancellationToken);
        var projectTasks = await Read("Projects", "ProjectTasks");
        await LoadBillingAsync(data, user, invoices, billingItems, projectTasks, money, Local, cancellationToken);

        if (options?.Profitability is { } profitability)
        {
            await LoadProfitabilityAsync(data, user, profitability, money, cancellationToken);
        }

        if (options?.Projects == true)
        {
            await LoadProjectsAsync(data, user, period, projectTasks, money, cancellationToken);
        }

        foreach (var row in await Read("Changes", "Changes"))
        {
            var state = row.Text("State");
            var backedOut = string.Equals(state, "BackedOut", StringComparison.OrdinalIgnoreCase);
            var done = backedOut || string.Equals(state, "Implemented", StringComparison.OrdinalIgnoreCase) || string.Equals(state, "Closed", StringComparison.OrdinalIgnoreCase);

            data.Changes.Add(new KpiChange(row.Text("TicketId"), done && row.Utc("ActualEndUtc") is { } ended ? Local(ended) : null, backedOut));
        }

        money.AddIssues();

        return data;
    }

    private async Task LoadStagesAsync(ProfessionalServicesKpiData data, CancellationToken cancellationToken)
    {
        var stages = _serviceProvider.GetService<ITimeStageManager>();
        var categories = _serviceProvider.GetService<ITimeCategoryManager>();

        if (stages is null || categories is null)
        {
            return;
        }

        var billable = (await categories.GetAllAsync(cancellationToken))
            .Where(category => string.Equals(category.Code, ProfessionalServicesAnalyticsConstants.BillableCategoryCode, StringComparison.OrdinalIgnoreCase))
            .SelectMany(category => new[] { category.ItemId, category.Name, category.Code })
            .Where(value => !string.IsNullOrEmpty(value))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var stage in await stages.GetAllAsync(cancellationToken))
        {
            var isBillable = stage.CategoryIds?.Any(billable.Contains) == true;

            data.Stages.Add(new KpiStage(stage.ItemId, isBillable, isBillable));
        }
    }

    private async Task LoadStaffAsync(ProfessionalServicesKpiData data, ClaimsPrincipal user, KpiPeriod period, IReadOnlyList<KpiRow> timeEntries, CancellationToken cancellationToken)
    {
        var staffMembers = _serviceProvider.GetService<IStaffMemberManager>();
        var capacityByUser = new Dictionary<string, decimal>(StringComparer.Ordinal);

        if (staffMembers is not null)
        {
            // The data set gives the days its Date condition asks for (without one, the next four weeks from today), at
            // most 92 per read: the period is read in parts of that size.
            var days = new List<KpiRow>();

            for (var from = period.Start; from <= period.End; from = from.AddDays(CapacityDaysPerRead))
            {
                var to = from.AddDays(CapacityDaysPerRead - 1) is var last && last < period.End ? last : period.End;

                days.AddRange(await ReadAsync(data, "ResourcePlanning", "CapacityDays", user, [Between("Date", from, to)], cancellationToken));
            }

            var capacityByMember = days
                .Where(row => row.Date("Date") is { } day && period.Contains(day))
                .GroupBy(row => row.Text("StaffMemberId"), StringComparer.Ordinal)
                .Where(group => !string.IsNullOrEmpty(group.Key));

            foreach (var group in capacityByMember)
            {
                if (await staffMembers.FindByIdAsync(group.Key, cancellationToken) is { UserId: { Length: > 0 } userId })
                {
                    capacityByUser[userId] = group.Sum(row => row.Decimal("CapacityHours") ?? 0);
                }
            }
        }

        var rates = _serviceProvider.GetService<IRateResolver>();
        var people = data.TimeEntries.Select(entry => entry.Staff).Concat(capacityByUser.Keys).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal);
        var workRoles = WorkRoles(timeEntries);

        foreach (var person in people)
        {
            var role = workRoles.GetValueOrDefault(person);

            if (rates is not null && !string.IsNullOrEmpty(role))
            {
                var member = staffMembers is null ? null : await staffMembers.FindByUserIdAsync(person, cancellationToken);
                var resolution = await rates.ResolveAsync(new RateRequest { Date = period.End, WorkRoleId = role, StageBillable = true, StaffMemberId = member?.ItemId, Currency = data.Currency }, cancellationToken);

                if (resolution.Succeeded && resolution.BillRate is { } bill && !data.StandardRates.ContainsKey(role))
                {
                    data.StandardRates[role] = bill.Amount;
                }
            }

            data.Staff.Add(new KpiStaff(person, role, (long)Math.Round(capacityByUser.GetValueOrDefault(person) * 60m)));
        }
    }

    // The work role of each person: the one most of their entries in the period were logged under.
    private static Dictionary<string, string> WorkRoles(IReadOnlyList<KpiRow> timeEntries)
        => timeEntries
            .Where(row => !string.IsNullOrEmpty(row.Text("UserId")) && !string.IsNullOrEmpty(row.Text("WorkRoleId")))
            .GroupBy(row => row.Text("UserId"), StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.GroupBy(row => row.Text("WorkRoleId"), StringComparer.Ordinal).OrderByDescending(roles => roles.Sum(row => row.Long("Minutes"))).First().Key,
                StringComparer.Ordinal);

    private async Task LoadTicketsAsync(ProfessionalServicesKpiData data, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        // Service Levels says which targets were met and which breached, running ones too.
        var timers = (await ReadAsync(data, ServiceLevelsSource, ServiceLevelTimersDataSet, user, [Equal("SubjectKind", TicketSubjectKind)], cancellationToken))
            .Where(row => row.Text("SubjectKind") == TicketSubjectKind && !string.IsNullOrEmpty(row.Text("SubjectId")))
            .GroupBy(row => row.Text("SubjectId"), StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<KpiTimer>)[.. group.Select(row => new KpiTimer(
                    row.Text("Metric"),
                    row.Flag("Met"),
                    row.Flag("Breached"),
                    row.Decimal("ElapsedMinutes") is { } minutes ? (long)Math.Round(minutes * 60m) : null,
                    row.Utc("EndedUtc")))],
                StringComparer.Ordinal);

        foreach (var row in await ReadAsync(data, "Tickets", "Tickets", user, [], cancellationToken))
        {
            if (row.Utc("CreatedUtc") is not { } created)
            {
                continue;
            }

            var id = row.Text("TicketId");
            var category = row.Text("StatusCategory");
            var status = string.Equals(category, "Solved", StringComparison.OrdinalIgnoreCase) || string.Equals(category, "Closed", StringComparison.OrdinalIgnoreCase)
                ? category
                : KpiTicket.Open;
            var score = row.Decimal("SatisfactionScore");

            // Approximations of the data set: the solve it shows stands for the first solve, and all of the agents' replies
            // for those before it.
            data.Tickets.Add(new KpiTicket(
                id,
                row.Text("AccountId"),
                row.Text("Priority"),
                created,
                row.Utc("SolvedUtc"),
                (int)row.Long("ReopenCount"),
                (int)row.Long("AgentReplyCount"),
                status,
                row.Flag("RatingRequested"),
                score.HasValue ? (int)Math.Round(score.Value) : null,
                timers.GetValueOrDefault(id ?? string.Empty) ?? [],
                row.Text("DeskId"),
                row.Text("Desk")));
        }
    }

    // Recurring revenue is what agreements in force bill each month: an Active agreement until the day after its last
    // day; a cancelled one until the day it was cancelled; an expired or renewed one until the day after its last day.
    // Drafts, agreements waiting for a signature and paused ones bill nothing. A renewal continues the agreement it
    // renews: the old version ends the day before the new one starts, so the two are never counted together.
    private async Task LoadAgreementsAsync(ProfessionalServicesKpiData data, ClaimsPrincipal user, KpiPeriod period, IReadOnlyList<KpiRow> recurringLines, MoneyConverter money, Func<DateTime, DateOnly> local, CancellationToken cancellationToken)
    {
        var recurring = new Dictionary<string, decimal>(StringComparer.Ordinal);

        foreach (var row in recurringLines)
        {
            // The quantity billing reads: the fixed quantity, or what the line's source (devices, contacts) gives. A line
            // whose source can't tell isn't billed.
            if (row.Decimal("CurrentQuantity") is not { } quantity)
            {
                continue;
            }

            var monthly = quantity * (row.Decimal("UnitPrice") ?? 0) / Months(row.Text("Frequency"));

            if (await money.ConvertAsync(monthly, row.Text("Currency"), period.End, "Agreements", "AgreementRecurringLines", cancellationToken) is { } amount)
            {
                var id = row.Text("AgreementId") ?? string.Empty;

                recurring[id] = recurring.GetValueOrDefault(id) + amount;
            }
        }

        foreach (var row in await ReadAsync(data, "Agreements", "AgreementBalances", user, [], cancellationToken))
        {
            data.EntitlementBalances.Add(new KpiEntitlementBalance(
                row.Text("AgreementId"),
                row.Text("EntitlementName"),
                row.Text("EntitlementKind"),
                row.Date("PeriodStart"),
                row.Date("PeriodEnd"),
                row.Decimal("Allowance"),
                row.Decimal("Used"),
                row.Decimal("UsedPercent")));
        }

        foreach (var row in await ReadAsync(data, "Agreements", "AgreementRegister", user, [], cancellationToken))
        {
            if (row.Date("StartDate") is not { } start)
            {
                continue;
            }

            var id = row.Text("AgreementId");
            var status = row.Text("Status");
            var dayAfterEnd = row.Date("EndDate")?.AddDays(1);
            var (bills, ended) = status switch
            {
                "Active" => (true, dayAfterEnd),
                "Canceled" => row.Utc("CanceledUtc") is { } canceled ? (true, local(canceled)) : (false, null),
                "Expired" or "Renewed" => (dayAfterEnd.HasValue, dayAfterEnd),
                _ => (false, (DateOnly?)null),
            };
            decimal? monthly = bills && recurring.TryGetValue(id ?? string.Empty, out var amount) && amount != 0 ? amount : null;

            data.Agreements.Add(new KpiAgreement(
                id,
                row.Text("AccountId"),
                row.Text("Kind"),
                start,
                ended,
                monthly,
                KpiFrequency.Month,
                IsRenewal: !string.IsNullOrEmpty(row.Text("ParentAgreementId")),
                EndedByRenewal: status == "Renewed",
                Number: row.Text("Number"),
                Name: row.Text("Name"),
                End: row.Date("EndDate"),
                Status: status,
                RenewalOf: row.Text("ParentAgreementId")));
        }
    }

    // What each agreement in force in the period earned and cost, as the Agreements block computes it from every source
    // registered with it: the same figures as the agreement's own, at the reporting currency's rate of the period's last
    // day. The service doesn't check who asks, so this does.
    private async Task LoadProfitabilityAsync(ProfessionalServicesKpiData data, ClaimsPrincipal user, KpiPeriod period, MoneyConverter money, CancellationToken cancellationToken)
    {
        var agreements = data.Agreements
            .Where(agreement => !string.IsNullOrEmpty(agreement.Id) && agreement.Start <= period.End && (agreement.CancelledOn is not { } ended || ended > period.Start))
            .ToList();

        if (agreements.Count == 0 || _serviceProvider.GetService<AgreementProfitabilityService>() is not { } profitability)
        {
            return;
        }

        if (_serviceProvider.GetService<IAuthorizationService>() is not { } authorization || !await authorization.AuthorizeAsync(user, AgreementsPermissions.ViewAgreementFinancials))
        {
            AddIssue(data, new KpiDataIssue("Agreements", AgreementProfitabilityName, KpiDataIssueKind.NotPermitted));

            return;
        }

        var failed = 0;

        foreach (var agreement in agreements)
        {
            if (await profitability.GetAsync(agreement.Id, period.Start, period.End, cancellationToken) is not { } result)
            {
                continue;
            }

            if (!string.IsNullOrEmpty(result.Error))
            {
                _logger.LogWarning("The profitability of agreement {AgreementId} is left out of the professional services KPIs: {Error}.", agreement.Id, result.Error);
                failed++;

                continue;
            }

            if (await money.RateAsync(result.Currency, period.End, "Agreements", AgreementProfitabilityName, cancellationToken) is not { } rate)
            {
                continue;
            }

            decimal ToReporting(decimal amount) => rate == 1 ? amount : money.Round(amount * rate);

            data.AgreementEconomics.Add(new AgreementEconomics(
                agreement.Id,
                ToReporting(result.Revenue),
                (long)Math.Round(result.Minutes),
                result.EffectiveHourlyRate is { } hourly ? ToReporting(hourly) : null,
                ToReporting(result.TimeCost),
                ToReporting(result.ExpenseCost),
                ToReporting(result.PartsCost),
                ToReporting(result.GrossProfit),
                result.MarginPercent));
        }

        if (failed > 0)
        {
            AddIssue(data, new KpiDataIssue("Agreements", AgreementProfitabilityName, KpiDataIssueKind.NoProfitability, Count: failed));
        }
    }

    // Invoices with the billable items posted to them as their lines, so a line knows its source and project;
    // what the items don't explain is a line of its own. Each invoice is taken at its rate of the issue day to the
    // reporting currency. What was paid is dated by the payments and the credit notes; what is no longer due without
    // either (an adjustment or a write-off) is dated on the issue day. Unbilled work is the approved items not on an
    // invoice, at the rate of their day.
    private async Task LoadBillingAsync(ProfessionalServicesKpiData data, ClaimsPrincipal user, IReadOnlyList<KpiRow> invoices, IReadOnlyList<KpiRow> items, IReadOnlyList<KpiRow> projectTasks, MoneyConverter money, Func<DateTime, DateOnly> local, CancellationToken cancellationToken)
    {
        var itemsByInvoice = items
            .Where(row => !string.IsNullOrEmpty(row.Text("InvoiceId")))
            .ToLookup(row => row.Text("InvoiceId"), StringComparer.Ordinal);

        // Agreement Billing makes its invoices itself, without billable items: their lines say what they bill.
        var agreementLines = (await ReadAsync(data, "Invoicing", "InvoiceLines", user, [], cancellationToken))
            .Where(row => AgreementInvoiceLines.AgreementOf(row.Text("SourceType"), row.Text("SourceId")) is not null)
            .ToLookup(row => row.Text("InvoiceId") ?? string.Empty, StringComparer.Ordinal);
        var milestoneProjects = AgreementInvoiceLines.ProjectsByMilestone(
            (await ReadAsync(data, "Agreements", "AgreementMilestones", user, [], cancellationToken))
                .Select(row => (row.Text("AgreementId"), row.Text("MilestoneId"), row.Text("DueOn"))),
            projectTasks.Select(row => (row.Text("TaskId"), row.Text("Number"), row.Text("ProjectId"))));
        var payments = (await ReadAsync(data, "Invoicing", "InvoicePayments", user, [], cancellationToken))
            .ToLookup(row => row.Text("InvoiceId") ?? string.Empty, StringComparer.Ordinal);
        var credits = (await ReadAsync(data, "Invoicing", "CreditNotes", user, [], cancellationToken))
            .Where(row => string.Equals(row.Text("Status"), "Issued", StringComparison.OrdinalIgnoreCase))
            .ToLookup(row => row.Text("InvoiceId") ?? string.Empty, StringComparer.Ordinal);

        foreach (var row in invoices)
        {
            if (row.Date("IssueDate") is not { } issued || row.Text("Status") is "Draft" or "PendingApproval" or "Void")
            {
                continue;
            }

            // The invoices data set names its ID field ItemId, as every commerce data set does.
            var id = row.Text("ItemId") ?? string.Empty;
            var total = row.Decimal("Total") ?? 0;
            var currency = row.Text("Currency");

            // The rate the invoice was issued at, when it is to the reporting currency; else the rate of its issue day.
            var rate = row.Decimal("ExchangeRate") is { } issuedRate && MoneyConverter.Same(row.Text("BaseCurrency"), data.Currency)
                ? issuedRate
                : await money.RateAsync(currency, issued, "Invoicing", "Invoices", cancellationToken);

            if (rate is not { } invoiceRate)
            {
                continue;
            }

            decimal ToReporting(decimal amount) => money.Round(amount * invoiceRate);

            var lines = itemsByInvoice[id]
                .Select(item => new KpiInvoiceLine(
                    string.IsNullOrEmpty(item.Text("SourceType")) ? null : ProfessionalServicesKpiCalculator.Source(item.Text("SourceType"), item.Text("SourceId")),
                    item.Text("ProjectId"),
                    ToReporting(item.Decimal("Amount") ?? 0)))
                .Concat(agreementLines[id].Select(line => new KpiInvoiceLine(
                    null,
                    AgreementInvoiceLines.ProjectOf(line.Text("SourceId"), milestoneProjects),
                    ToReporting((line.Decimal("Net") ?? 0) - (line.Decimal("DocumentDiscount") ?? 0)))))
                .ToList();
            var totalInReporting = row.Decimal("TotalInBaseCurrency") is { } baseTotal && MoneyConverter.Same(row.Text("BaseCurrency"), data.Currency)
                ? baseTotal
                : ToReporting(total);
            var rest = totalInReporting - lines.Sum(line => line.Amount);

            if (rest != 0)
            {
                lines.Add(new KpiInvoiceLine(null, null, rest));
            }

            var settled = new List<KpiPayment>();
            var datedInCurrency = 0m;

            foreach (var payment in payments[id])
            {
                if (payment.Utc("RecordedUtc") is { } recorded && payment.Decimal("Amount") is { } paid)
                {
                    settled.Add(new KpiPayment(local(recorded), ToReporting(paid)));
                    datedInCurrency += paid;
                }
            }

            foreach (var credit in credits[id])
            {
                if (credit.Date("IssueDate") is { } day && credit.Decimal("AmountApplied") is { } applied && applied != 0)
                {
                    settled.Add(new KpiPayment(day, ToReporting(applied)));
                    datedInCurrency += applied;
                }
            }

            var undated = total - (row.Decimal("AmountDue") ?? total) - datedInCurrency;

            if (undated != 0)
            {
                settled.Add(new KpiPayment(issued, ToReporting(undated)));
            }

            data.Invoices.Add(new KpiInvoice(id, row.Text("BillToId"), issued, row.Date("DueDate") ?? issued, lines, settled));
        }

        foreach (var row in items)
        {
            // Unbilled work counts approved items only: not those waiting for review, deferred or marked non-billable.
            if (!string.IsNullOrEmpty(row.Text("InvoiceId")) || !string.Equals(row.Text("ReviewState"), "Approved", StringComparison.Ordinal) || row.Date("Date") is not { } date)
            {
                continue;
            }

            if (await money.ConvertAsync(row.Decimal("Amount") ?? 0, row.Text("Currency"), date, "Invoicing", "BillingReviewItems", cancellationToken) is { } amount)
            {
                var source = string.IsNullOrEmpty(row.Text("SourceType")) ? null : ProfessionalServicesKpiCalculator.Source(row.Text("SourceType"), row.Text("SourceId"));

                data.BillableItems.Add(new KpiBillableItem(row.Text("ItemId"), source, row.Text("PartyId"), amount, date, null));
            }
        }
    }

    private async Task LoadProjectsAsync(ProfessionalServicesKpiData data, ClaimsPrincipal user, KpiPeriod period, IReadOnlyList<KpiRow> projectTasks, MoneyConverter money, CancellationToken cancellationToken)
    {
        // The project's own budget, actual cost and forecast, the figures its page shows, in its currency.
        var budgets = new Dictionary<string, (decimal Budget, decimal Actual, decimal? Forecast)>(StringComparer.Ordinal);

        foreach (var row in await ReadAsync(data, "Projects", "ProjectBudgets", user, [], cancellationToken))
        {
            if (await money.RateAsync(row.Text("Currency"), period.End, "Projects", "ProjectBudgets", cancellationToken) is { } rate)
            {
                decimal ToReporting(decimal amount) => rate == 1 ? amount : money.Round(amount * rate);

                budgets[row.Text("ProjectId") ?? string.Empty] = (
                    ToReporting(row.Decimal("PlannedAmount") ?? 0),
                    ToReporting(row.Decimal("ActualAmount") ?? 0),
                    row.Decimal("ForecastAmount") is { } forecast ? ToReporting(forecast) : (decimal?)null);
            }
        }

        // Percent complete by effort: the tasks' percent complete weighted by their estimates.
        var progress = projectTasks
            .GroupBy(row => row.Text("ProjectId"), StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key ?? string.Empty,
                group =>
                {
                    var hours = group.Sum(row => row.Decimal("EstimateHours") ?? 0);

                    return hours == 0 ? 0 : group.Sum(row => (row.Decimal("EstimateHours") ?? 0) * (row.Decimal("PercentComplete") ?? 0)) / hours;
                },
                StringComparer.Ordinal);

        foreach (var row in await ReadAsync(data, "Projects", "Projects", user, [], cancellationToken))
        {
            var id = row.Text("ProjectId");
            var (budget, actual, forecast) = budgets.GetValueOrDefault(id ?? string.Empty);
            var name = string.Join(" ", new[] { row.Text("Number"), row.Text("Name") }.Where(part => !string.IsNullOrWhiteSpace(part)));

            // No baseline plan is published, so the schedule index is left out (a planned percent of 0).
            data.Projects.Add(new KpiProject(id, row.Text("AccountId"), row.Text("BillingMethod"), row.Date("StartDate") ?? DateOnly.MinValue, budget, budget, progress.GetValueOrDefault(id ?? string.Empty), 0, actual, forecast, name.Length == 0 ? null : name));
        }
    }

    private static decimal Months(string frequency)
        => frequency switch
        {
            "Quarterly" or "Quarter" => 3,
            "SemiAnnually" or "HalfYear" => 6,
            "Annually" or "Yearly" or "Year" => 12,
            _ => 1,
        };

    // The currency most money rows are in, for a site without a reporting currency.
    private static string MostUsedCurrency(params IReadOnlyList<KpiRow>[] rowSets)
        => rowSets
            .SelectMany(rows => rows)
            .Select(row => row.Text("Currency"))
            .Where(code => !string.IsNullOrEmpty(code))
            .GroupBy(code => code.ToUpperInvariant(), StringComparer.Ordinal)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key, StringComparer.Ordinal)
            .FirstOrDefault()?.Key;

    private static DataCondition Equal(string field, string value)
        => new()
        {
            Field = field,
            Operator = DataFilterOperator.Equals,
            Values = [value],
        };

    internal static DataCondition Between(string field, DateOnly from, DateOnly to)
        => new()
        {
            Field = field,
            Operator = DataFilterOperator.Between,
            Values = [from.ToDateTime(TimeOnly.MinValue), to.ToDateTime(TimeOnly.MinValue)],
        };

    /// <summary>
    /// Reads some fields of a data set as a person; <see langword="null"/> when its data source isn't enabled or it can't
    /// be read.
    /// </summary>
    internal async Task<IReadOnlyList<KpiRow>> ReadFieldsAsync(string source, string dataSet, ClaimsPrincipal user, IReadOnlyList<DataCondition> conditions, IEnumerable<string> fields, CancellationToken cancellationToken = default)
    {
        if (_dataSources.GetDataSource(source) is null)
        {
            return null;
        }

        try
        {
            var (rows, _) = await ReadTableAsync(source, dataSet, user, conditions, new HashSet<string>(fields, StringComparer.Ordinal), cancellationToken);

            return rows;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "The data set {DataSet} couldn't be read.", dataSet);

            return null;
        }
    }

    private async Task<(IReadOnlyList<KpiRow> Rows, bool Truncated)> ReadTableAsync(string source, string dataSet, ClaimsPrincipal user, IReadOnlyList<DataCondition> conditions, HashSet<string> fields, CancellationToken cancellationToken)
    {
        var dataSource = _dataSources.GetDataSource(source);

        if (dataSource is null)
        {
            return ([], false);
        }

        var table = await dataSource.ReadRowsAsync(new DataSourceQuery
        {
            DataSet = dataSet,
            Fields = fields,
            Conditions = [.. conditions],
            MaxRows = ProfessionalServicesAnalyticsConstants.MaxRows,
            Context = new DataSourceContext { User = user },
        }, ProfessionalServicesAnalyticsConstants.MaxRows, cancellationToken);
        var indexes = (table.Fields ?? [])
            .Select((field, index) => (field.Name, index))
            .GroupBy(field => field.Name, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().index, StringComparer.Ordinal);

        return ([.. table.Rows.Select(row => new KpiRow(indexes, row))], table.Truncated);
    }

    private async Task<IReadOnlyList<KpiRow>> ReadAsync(ProfessionalServicesKpiData data, string source, string dataSet, ClaimsPrincipal user, IReadOnlyList<DataCondition> conditions, CancellationToken cancellationToken)
    {
        if (_dataSources.GetDataSource(source) is null)
        {
            return [];
        }

        try
        {
            var (rows, truncated) = await ReadTableAsync(source, dataSet, user, conditions, new HashSet<string>(StringComparer.Ordinal), cancellationToken);

            if (truncated)
            {
                _logger.LogWarning("The professional services KPIs read the first {MaxRows} rows of the data set {DataSet}; the rest were left out.", ProfessionalServicesAnalyticsConstants.MaxRows, dataSet);
                AddIssue(data, new KpiDataIssue(source, dataSet, KpiDataIssueKind.Truncated));
            }

            return rows;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "The professional services KPIs couldn't read the data set {DataSet}; its records are left out.", dataSet);
            AddIssue(data, new KpiDataIssue(source, dataSet, KpiDataIssueKind.Unreadable));

            return [];
        }
    }

    private static void AddIssue(ProfessionalServicesKpiData data, KpiDataIssue issue)
    {
        if (!data.Issues.Contains(issue))
        {
            data.Issues.Add(issue);
        }
    }

    /// <summary>
    /// Converts amounts to the reporting currency at the rate of their day, and counts the amounts of each data set and
    /// currency it has no rate for.
    /// </summary>
    private sealed class MoneyConverter
    {
        private readonly ProfessionalServicesKpiData _data;
        private readonly IExchangeRateService _rates;
        private readonly Dictionary<(string Currency, DateOnly Date), decimal?> _cache = [];
        private readonly Dictionary<(string Source, string DataSet, string Currency), int> _missing = [];

        public MoneyConverter(ProfessionalServicesKpiData data, IExchangeRateService rates)
        {
            _data = data;
            _rates = rates;
        }

        public static bool Same(string currency, string other)
            => !string.IsNullOrEmpty(currency) && string.Equals(currency, other, StringComparison.OrdinalIgnoreCase);

        // An amount of the reporting currency, rounded to its minor unit.
        public decimal Round(decimal amount)
            => CurrencyScale.Round(amount, _data.Currency);

        // What one unit of the currency was worth in the reporting currency on a day: 1 for the same currency (or an
        // amount without a currency, or no reporting currency), null when no rate is known.
        public async Task<decimal?> RateAsync(string currency, DateOnly date, string source, string dataSet, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(currency) || string.IsNullOrEmpty(_data.Currency) || Same(currency, _data.Currency))
            {
                return 1;
            }

            var key = (currency.ToUpperInvariant(), date);

            if (!_cache.TryGetValue(key, out var rate))
            {
                rate = _rates is null ? null : (await _rates.GetRateAsync(currency, _data.Currency, date, cancellationToken))?.Rate;
                _cache[key] = rate;
            }

            if (rate is null)
            {
                var missing = (source, dataSet, currency.ToUpperInvariant());
                _missing[missing] = _missing.GetValueOrDefault(missing) + 1;
            }

            return rate;
        }

        public async Task<decimal?> ConvertAsync(decimal amount, string currency, DateOnly date, string source, string dataSet, CancellationToken cancellationToken)
            => await RateAsync(currency, date, source, dataSet, cancellationToken) is { } rate
                ? (rate == 1 ? amount : Round(amount * rate))
                : null;

        public void AddIssues()
        {
            foreach (var ((source, dataSet, currency), count) in _missing.OrderBy(pair => pair.Key.DataSet, StringComparer.Ordinal).ThenBy(pair => pair.Key.Currency, StringComparer.Ordinal))
            {
                _data.Issues.Add(new KpiDataIssue(source, dataSet, KpiDataIssueKind.NoExchangeRate, currency, count));
            }
        }
    }

    /// <summary>
    /// A row of a data set, read by field name.
    /// </summary>
    internal sealed class KpiRow
    {
        private readonly IReadOnlyDictionary<string, int> _fields;
        private readonly IReadOnlyList<object> _values;

        public KpiRow(IReadOnlyDictionary<string, int> fields, IReadOnlyList<object> values)
        {
            _fields = fields;
            _values = values;
        }

        public string Text(string field)
            => Value(field) switch
            {
                null => null,
                string text => text,
                IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
                var other => other.ToString(),
            };

        public decimal? Decimal(string field)
            => Value(field) switch
            {
                null => null,
                decimal value => value,
                double value => (decimal)value,
                float value => (decimal)value,
                long value => value,
                int value => value,
                string text when decimal.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed) => parsed,
                _ => null,
            };

        public bool Flag(string field)
            => Value(field) switch
            {
                bool value => value,
                string text => bool.TryParse(text, out var parsed) && parsed,
                _ => false,
            };

        public long Long(string field)
            => (long)Math.Round(Decimal(field) ?? 0);

        public DateTime? Utc(string field)
            => Value(field) switch
            {
                DateTime value => DateTime.SpecifyKind(value, DateTimeKind.Utc),
                DateTimeOffset value => value.UtcDateTime,
                string text when DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsed) => parsed,
                _ => null,
            };

        public DateOnly? Date(string field)
            => Value(field) switch
            {
                DateOnly value => value,
                DateTime value => DateOnly.FromDateTime(value),
                DateTimeOffset value => DateOnly.FromDateTime(value.DateTime),
                string text when DateOnly.TryParse(text, CultureInfo.InvariantCulture, out var parsed) => parsed,
                _ => null,
            };

        private object Value(string field)
            => _fields.TryGetValue(field, out var index) && index < _values.Count ? _values[index] : null;
    }
}
