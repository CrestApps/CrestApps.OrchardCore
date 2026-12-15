using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.Psa.Analytics.Kpis;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.DataSources;

namespace CrestApps.OrchardCore.Psa.Analytics.Services;

/// <summary>
/// Reads the records of the PSA KPIs from the data sets the blocks publish, as the person the KPIs are for, and joins
/// them by ID: a person sees KPIs only over the records they may see, because every data set applies its own scope.
/// Configuration that no data set publishes (Time Tracker stages, rates) comes from the owning block's services.
/// A data source that isn't enabled leaves its records out.
/// </summary>
internal sealed class PsaKpiDataLoader
{
    private readonly IDataSourceManager _dataSources;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    public PsaKpiDataLoader(IDataSourceManager dataSources, IServiceProvider serviceProvider, ILogger<PsaKpiDataLoader> logger)
    {
        _dataSources = dataSources;
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    /// <summary>
    /// Loads the records of a period as a person.
    /// </summary>
    public async Task<PsaKpiData> LoadAsync(ClaimsPrincipal user, KpiPeriod period, TimeZoneInfo timeZone, string currency, CancellationToken cancellationToken = default)
    {
        var data = new PsaKpiData { Currency = currency };
        DateOnly Local(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), timeZone));

        await LoadStagesAsync(data, cancellationToken);

        // Time: the approved entries, and the approvals expected of people.
        // The entries are read once: the work roles of people come from the same rows (WP16-T04, the largest data set).
        var timeEntries = await ReadAsync("TimeApproval", "TimeEntries", user, cancellationToken);

        foreach (var row in timeEntries)
        {
            if (row.Utc("StartUtc") is not { } start || row.Text("ApprovalState") is not ("Approved" or "Posted"))
            {
                continue;
            }

            var kind = row.Text("ChargedToKind");
            var target = row.Text("ChargedToId");

            data.TimeEntries.Add(new KpiTimeEntry(
                row.Text("EntryId"),
                row.Text("UserId"),
                Local(start),
                row.Text("StageId"),
                row.Long("Minutes"),
                kind == "Agreement" ? target : null,
                kind == "Project" ? target : null,
                kind == "Account" ? target : null));
        }

        foreach (var row in await ReadAsync("TimeApproval", "TimeApprovalCompliance", user, cancellationToken))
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
        await LoadAgreementsAsync(data, user, cancellationToken);
        await LoadBillingAsync(data, user, cancellationToken);

        foreach (var row in await ReadAsync("Expenses", "ExpenseItems", user, cancellationToken))
        {
            if (row.Date("Date") is { } date)
            {
                data.Expenses.Add(new KpiCost(row.Text("ExpenseId"), date, row.Text("AgreementId"), row.Text("ProjectId"), row.Decimal("ConvertedAmount") ?? row.Decimal("Amount") ?? 0));
            }
        }

        await LoadProjectsAsync(data, user, cancellationToken);

        foreach (var row in await ReadAsync("Changes", "Changes", user, cancellationToken))
        {
            var state = row.Text("State");
            var backedOut = string.Equals(state, "BackedOut", StringComparison.OrdinalIgnoreCase);
            var done = backedOut || string.Equals(state, "Implemented", StringComparison.OrdinalIgnoreCase) || string.Equals(state, "Closed", StringComparison.OrdinalIgnoreCase);

            data.Changes.Add(new KpiChange(row.Text("TicketId"), done && row.Utc("ActualEndUtc") is { } ended ? Local(ended) : null, backedOut));
        }

        return data;
    }

    private async Task LoadStagesAsync(PsaKpiData data, CancellationToken cancellationToken)
    {
        var stages = _serviceProvider.GetService<ITimeStageManager>();
        var categories = _serviceProvider.GetService<ITimeCategoryManager>();

        if (stages is null || categories is null)
        {
            return;
        }

        var billable = (await categories.GetAllAsync(cancellationToken))
            .Where(category => string.Equals(category.Code, PsaAnalyticsConstants.BillableCategoryCode, StringComparison.OrdinalIgnoreCase))
            .SelectMany(category => new[] { category.ItemId, category.Name, category.Code })
            .Where(value => !string.IsNullOrEmpty(value))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var stage in await stages.GetAllAsync(cancellationToken))
        {
            var isBillable = stage.CategoryIds?.Any(billable.Contains) == true;

            data.Stages.Add(new KpiStage(stage.ItemId, isBillable, isBillable));
        }
    }

    private async Task LoadStaffAsync(PsaKpiData data, ClaimsPrincipal user, KpiPeriod period, IReadOnlyList<KpiRow> timeEntries, CancellationToken cancellationToken)
    {
        var staffMembers = _serviceProvider.GetService<IStaffMemberManager>();
        var capacityByUser = new Dictionary<string, decimal>(StringComparer.Ordinal);

        if (staffMembers is not null)
        {
            var capacityByMember = (await ReadAsync("ResourcePlanning", "CapacityDays", user, cancellationToken))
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
            decimal cost = 0;

            if (rates is not null && !string.IsNullOrEmpty(role))
            {
                var member = staffMembers is null ? null : await staffMembers.FindByUserIdAsync(person, cancellationToken);
                var resolution = await rates.ResolveAsync(new RateRequest { Date = period.End, WorkRoleId = role, StageBillable = true, StaffMemberId = member?.ItemId, Currency = data.Currency }, cancellationToken);

                if (resolution.Succeeded)
                {
                    cost = resolution.CostRate?.Amount ?? 0;

                    if (resolution.BillRate is { } bill && !data.StandardRates.ContainsKey(role))
                    {
                        data.StandardRates[role] = bill.Amount;
                    }
                }
            }

            data.Staff.Add(new KpiStaff(person, role, cost, (long)Math.Round(capacityByUser.GetValueOrDefault(person) * 60m)));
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

    private async Task LoadTicketsAsync(PsaKpiData data, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var timers = (await ReadAsync("Tickets", "TicketServiceLevelAttainment", user, cancellationToken))
            .Where(row => !string.IsNullOrEmpty(row.Text("TicketId")))
            .GroupBy(row => row.Text("TicketId"), StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<KpiTimer>)[.. group.Select(row => new KpiTimer(
                    row.Text("Metric"),
                    (long)Math.Round((row.Decimal("TargetMinutes") ?? 0) * 60m),
                    (long)Math.Round((row.Decimal("ElapsedMinutes") ?? 0) * 60m),
                    row.Utc("CompletedUtc")))],
                StringComparer.Ordinal);

        foreach (var row in await ReadAsync("Tickets", "Tickets", user, cancellationToken))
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

            // Approximations of the data set: the solve it shows stands for the first solve, and its public replies for
            // the agent replies before it.
            data.Tickets.Add(new KpiTicket(
                id,
                row.Text("AccountId"),
                row.Text("Priority"),
                created,
                row.Utc("SolvedUtc"),
                (int)row.Long("ReopenCount"),
                (int)row.Long("ReplyCount"),
                status,
                score.HasValue,
                score.HasValue ? (int)Math.Round(score.Value) : null,
                timers.GetValueOrDefault(id ?? string.Empty) ?? []));
        }
    }

    private async Task LoadAgreementsAsync(PsaKpiData data, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var recurring = (await ReadAsync("Agreements", "AgreementRecurringLines", user, cancellationToken))
            .GroupBy(row => row.Text("AgreementId"), StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key ?? string.Empty,
                group => group.Sum(row => (row.Decimal("Quantity") ?? 1) * (row.Decimal("UnitPrice") ?? 0) / Months(row.Text("Frequency"))),
                StringComparer.Ordinal);
        var granted = (await ReadAsync("Agreements", "AgreementBalances", user, cancellationToken))
            .Where(row => string.Equals(row.Text("EntitlementKind"), "Hours", StringComparison.OrdinalIgnoreCase))
            .GroupBy(row => row.Text("AgreementId"), StringComparer.Ordinal)
            .ToDictionary(group => group.Key ?? string.Empty, group => (long)Math.Round(group.Sum(row => row.Decimal("Allowance") ?? 0) * 60m), StringComparer.Ordinal);

        foreach (var row in await ReadAsync("Agreements", "AgreementRegister", user, cancellationToken))
        {
            if (row.Date("StartDate") is not { } start)
            {
                continue;
            }

            var id = row.Text("AgreementId");
            var status = row.Text("Status");
            var ended = status is "Cancelled" or "Expired" ? row.Date("EndDate") : null;
            decimal? monthly = recurring.TryGetValue(id ?? string.Empty, out var amount) && amount != 0 ? amount : null;

            data.Agreements.Add(new KpiAgreement(id, row.Text("AccountId"), row.Text("Kind"), start, ended?.AddDays(1), monthly, KpiFrequency.Month, granted.TryGetValue(id ?? string.Empty, out var minutes) ? minutes : null));
        }
    }

    // Invoices with the billable items posted to them as their lines, so a line knows its source, agreement and project;
    // what the items don't explain is a line of its own. What was paid is what is no longer due.
    private async Task LoadBillingAsync(PsaKpiData data, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var items = await ReadAsync("Invoicing", "BillingReviewItems", user, cancellationToken);
        var linesByInvoice = new Dictionary<string, List<KpiInvoiceLine>>(StringComparer.Ordinal);

        foreach (var row in items)
        {
            var source = string.IsNullOrEmpty(row.Text("SourceType")) ? null : PsaKpiCalculator.Source(row.Text("SourceType"), row.Text("SourceId"));
            var amount = row.Decimal("Amount") ?? 0;
            var invoice = row.Text("InvoiceId");

            if (row.Date("Date") is { } date)
            {
                data.BillableItems.Add(new KpiBillableItem(row.Text("ItemId"), source, row.Text("PartyId"), amount, date, invoice));
            }

            if (!string.IsNullOrEmpty(invoice))
            {
                if (!linesByInvoice.TryGetValue(invoice, out var lines))
                {
                    linesByInvoice[invoice] = lines = [];
                }

                lines.Add(new KpiInvoiceLine(source, row.Text("AgreementId"), row.Text("ProjectId"), amount));
            }
        }

        foreach (var row in await ReadAsync("Invoicing", "Invoices", user, cancellationToken))
        {
            if (row.Date("IssueDate") is not { } issued || string.Equals(row.Text("Status"), "Draft", StringComparison.OrdinalIgnoreCase) || string.Equals(row.Text("Status"), "Void", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var id = row.Text("InvoiceId");
            var total = row.Decimal("Total") ?? 0;
            var lines = linesByInvoice.GetValueOrDefault(id ?? string.Empty) ?? [];
            var rest = total - lines.Sum(line => line.Amount);

            if (rest != 0)
            {
                lines.Add(new KpiInvoiceLine(null, null, null, rest));
            }

            var paid = total - (row.Decimal("AmountDue") ?? total);

            data.Invoices.Add(new KpiInvoice(id, row.Text("BillToId"), issued, row.Date("DueDate") ?? issued, lines, paid == 0 ? [] : [new KpiPayment(issued, paid)]));
        }
    }

    private async Task LoadProjectsAsync(PsaKpiData data, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var budgets = (await ReadAsync("Projects", "ProjectBudgetLines", user, cancellationToken))
            .GroupBy(row => row.Text("ProjectId"), StringComparer.Ordinal)
            .ToDictionary(group => group.Key ?? string.Empty, group => group.Sum(row => row.Decimal("Amount") ?? 0), StringComparer.Ordinal);

        // Percent complete by effort: the tasks' percent complete weighted by their estimates.
        var progress = (await ReadAsync("Projects", "ProjectTasks", user, cancellationToken))
            .GroupBy(row => row.Text("ProjectId"), StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key ?? string.Empty,
                group =>
                {
                    var hours = group.Sum(row => row.Decimal("EstimateHours") ?? 0);

                    return hours == 0 ? 0 : group.Sum(row => (row.Decimal("EstimateHours") ?? 0) * (row.Decimal("PercentComplete") ?? 0)) / hours;
                },
                StringComparer.Ordinal);

        foreach (var row in await ReadAsync("Projects", "Projects", user, cancellationToken))
        {
            var id = row.Text("ProjectId");
            var budget = budgets.GetValueOrDefault(id ?? string.Empty);

            // No baseline plan is published, so the schedule index is left out (a planned percent of 0).
            data.Projects.Add(new KpiProject(id, row.Text("AccountId"), row.Text("BillingMethod"), row.Date("StartDate") ?? DateOnly.MinValue, budget, budget, progress.GetValueOrDefault(id ?? string.Empty), 0));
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

    private async Task<IReadOnlyList<KpiRow>> ReadAsync(string source, string dataSet, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var dataSource = _dataSources.GetDataSource(source);

        if (dataSource is null)
        {
            return [];
        }

        try
        {
            var table = await dataSource.ReadRowsAsync(new DataSourceQuery
            {
                DataSet = dataSet,
                Fields = new HashSet<string>(StringComparer.Ordinal),
                MaxRows = PsaAnalyticsConstants.MaxRows,
                Context = new DataSourceContext { User = user },
            }, PsaAnalyticsConstants.MaxRows, cancellationToken);
            var fields = table.Fields
                .Select((field, index) => (field.Name, index))
                .GroupBy(field => field.Name, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First().index, StringComparer.Ordinal);

            if (table.Truncated)
            {
                _logger.LogWarning("The PSA KPIs read the first {MaxRows} rows of the data set {DataSet}; the rest were left out.", PsaAnalyticsConstants.MaxRows, dataSet);
            }

            return [.. table.Rows.Select(row => new KpiRow(fields, row))];
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "The PSA KPIs couldn't read the data set {DataSet}; its records are left out.", dataSet);

            return [];
        }
    }

    private sealed class KpiRow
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
