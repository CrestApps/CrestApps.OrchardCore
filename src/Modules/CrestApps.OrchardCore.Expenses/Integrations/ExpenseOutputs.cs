using System.Globalization;
using CrestApps.OrchardCore.Expenses.Core.Services;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Staff.Services;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Expenses.Integrations;

/// <summary>
/// Gives a project the cost of the approved expenses charged to it (plan M11 F, M14 J), whether they are billed or not:
/// each at its amount in the project's currency when it was spent in it, else in the report's currency at the rate of
/// its day. Expenses not approved yet, or rejected, cost nothing here.
/// </summary>
internal sealed class ProjectExpenseCostSource : IProjectCostSource
{
    /// <summary>
    /// The kind of record an expense cost comes from.
    /// </summary>
    public const string Kind = "ExpenseItem";

    private readonly ExpenseReportStore _reports;

    public ProjectExpenseCostSource(ExpenseReportStore reports)
    {
        _reports = reports;
    }

    public async Task<IReadOnlyList<ProjectCost>> GetCostsAsync(Project project, IReadOnlyCollection<string> taskIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);

        var costs = new List<ProjectCost>();

        foreach (var report in await _reports.ListByProjectAsync(project.ItemId, cancellationToken))
        {
            if (report.Status is not (ExpenseReportStatus.Approved or ExpenseReportStatus.Reimbursed))
            {
                continue;
            }

            foreach (var item in report.Items.Where(item => item.Status == ExpenseItemStatus.Approved && string.Equals(item.ProjectId, project.ItemId, StringComparison.Ordinal)))
            {
                var inProjectCurrency = string.Equals(item.Currency, project.Currency, StringComparison.OrdinalIgnoreCase);

                costs.Add(new ProjectCost
                {
                    SourceKind = Kind,
                    SourceId = $"{report.ItemId}:{item.Id}",
                    Category = ProjectCostCategory.Expense,
                    Date = item.Date,
                    Amount = inProjectCurrency ? item.Amount : item.ConvertedAmount,
                    Currency = inProjectCurrency ? item.Currency : report.Currency,
                });
            }
        }

        return costs;
    }
}

/// <summary>
/// Hands what approved expense reports owe their people to payroll (plan M14 J): one input per report, its expenses paid
/// personally and approved, on the reimbursement pay code chosen in the Expenses settings (else the first enabled
/// reimbursement pay code), dated the day it was approved. A pay run that takes a report reimburses it; a voided run
/// gives it back. A report already reimbursed another way, such as by the reimbursement export, isn't offered.
/// </summary>
internal sealed class ExpenseReimbursementPayInputSource : IPayInputSource
{
    /// <summary>
    /// The kind of record a reimbursement comes from.
    /// </summary>
    public const string Kind = "ExpenseReport";

    private readonly ExpenseReportStore _reports;
    private readonly IExpenseReportService _service;
    private readonly IStaffMemberManager _staff;
    private readonly IPayCodeManager _codes;
    private readonly ISiteService _siteService;
    private readonly ILocalClock _localClock;

    public ExpenseReimbursementPayInputSource(
        ExpenseReportStore reports,
        IExpenseReportService service,
        IStaffMemberManager staff,
        IPayCodeManager codes,
        ISiteService siteService,
        ILocalClock localClock)
    {
        _reports = reports;
        _service = service;
        _staff = staff;
        _codes = codes;
        _siteService = siteService;
        _localClock = localClock;
    }

    public string SourceKind => Kind;

    public async Task<IReadOnlyList<PayInput>> GetInputsAsync(PayInputQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var reports = new List<(ExpenseReport Report, DateOnly Day)>();
        var candidates = (await _reports.ListByStatusAsync(ExpenseReportStatus.Approved, cancellationToken)).ToList();

        if (query.IncludeConsumed)
        {
            candidates.AddRange((await _reports.ListByStatusAsync(ExpenseReportStatus.Reimbursed, cancellationToken)).Where(report => !string.IsNullOrEmpty(report.PayInputConsumerId)));
        }

        foreach (var report in candidates)
        {
            if (report.Reimbursable <= 0m || report.DecidedUtc is not { } decided)
            {
                continue;
            }

            var day = DateOnly.FromDateTime((await _localClock.ConvertToLocalAsync(DateTime.SpecifyKind(decided, DateTimeKind.Utc))).DateTime);

            if ((query.PeriodStart.HasValue && day < query.PeriodStart.Value) || (query.PeriodEnd.HasValue && day > query.PeriodEnd.Value))
            {
                continue;
            }

            reports.Add((report, day));
        }

        if (reports.Count == 0)
        {
            return [];
        }

        var settings = await _siteService.GetSettingsAsync<ExpenseSettings>();
        var codes = await _codes.GetAllAsync(cancellationToken);
        var code = codes.FirstOrDefault(candidate => candidate.Enabled && string.Equals(candidate.ItemId, settings.ReimbursementPayCodeId, StringComparison.Ordinal))
            ?? codes.FirstOrDefault(candidate => candidate.Enabled && candidate.Kind == PayCodeKinds.Reimbursement);

        if (code is null)
        {
            return [];
        }

        var people = (await _staff.GetByUserIdsAsync(reports.Select(item => item.Report.UserId).Distinct(StringComparer.Ordinal), cancellationToken))
            .Where(member => !string.IsNullOrEmpty(member.UserId))
            .GroupBy(member => member.UserId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var inputs = new List<PayInput>();

        foreach (var (report, day) in reports)
        {
            if (people.GetValueOrDefault(report.UserId) is not { } member
                || (query.StaffMemberIds is { Count: > 0 } && !query.StaffMemberIds.Contains(member.ItemId)))
            {
                continue;
            }

            inputs.Add(new PayInput
            {
                SourceKind = Kind,
                SourceId = report.ItemId,
                StaffMemberId = member.ItemId,
                StaffMemberName = member.DisplayName,
                EmployeeNumber = member.EmployeeNumber,
                PayrollId = member.ExternalId ?? member.EmployeeNumber,
                PayScheduleId = query.PayScheduleId,
                PeriodStart = query.PeriodStart ?? day,
                PeriodEnd = query.PeriodEnd ?? day,
                PayCodeId = code.ItemId,
                Date = day,
                Amount = Math.Round(report.Reimbursable, 2, MidpointRounding.AwayFromZero),
                Consumed = !string.IsNullOrEmpty(report.PayInputConsumerId),
            });
        }

        return inputs;
    }

    public async Task MarkConsumedAsync(string consumerId, IReadOnlyCollection<string> sourceIds, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(consumerId);
        ArgumentNullException.ThrowIfNull(sourceIds);

        foreach (var id in sourceIds.Distinct(StringComparer.Ordinal))
        {
            await _service.SetPayrollConsumerAsync(id, consumerId, taken: true, cancellationToken);
        }
    }

    public async Task ReleaseAsync(string consumerId, IReadOnlyCollection<string> sourceIds, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(consumerId);
        ArgumentNullException.ThrowIfNull(sourceIds);

        foreach (var id in sourceIds.Distinct(StringComparer.Ordinal))
        {
            await _service.SetPayrollConsumerAsync(id, consumerId, taken: false, cancellationToken);
        }
    }
}

/// <summary>
/// Exports and anonymizes a person's expense reports. A report keeps its days, categories, amounts, currencies,
/// customers and decisions, which reimbursement, billing and the books need; what the person wrote (descriptions and
/// reasons) is removed, their name is replaced, and their details are scrubbed from the approver's reason. Receipts are
/// attachments and follow the Attachments rules.
/// </summary>
internal sealed class ExpensePersonalDataContributor : IPersonalDataContributor
{
    private readonly ExpenseReportStore _reports;

    public ExpensePersonalDataContributor(ExpenseReportStore reports)
    {
        _reports = reports;
    }

    public async Task ExportAsync(PersonalDataExportContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var report in await _reports.ListByUsersAsync(context.Subject.UserIds, cancellationToken))
        {
            var record = context.Add(ExpensesConstants.RecordKinds.ExpenseReport, report.ItemId, $"{report.Number} {report.Title}", report.CreatedUtc);

            record.Fields[nameof(ExpenseReport.Status)] = report.Status.ToString();
            record.Fields[nameof(ExpenseReport.Currency)] = report.Currency;
            record.Fields[nameof(ExpenseReport.RejectionReason)] = report.RejectionReason;

            for (var index = 0; index < report.Items.Count; index++)
            {
                var item = report.Items[index];
                var prefix = $"Expense{index + 1}.";

                record.Fields[prefix + nameof(ExpenseItem.Date)] = item.Date.ToString("O", CultureInfo.InvariantCulture);
                record.Fields[prefix + nameof(ExpenseItem.CategoryName)] = item.CategoryName;
                record.Fields[prefix + nameof(ExpenseItem.Description)] = item.Description;
                record.Fields[prefix + nameof(ExpenseItem.Merchant)] = item.Merchant;
                record.Fields[prefix + nameof(ExpenseItem.Amount)] = item.Amount.ToString(CultureInfo.InvariantCulture);
                record.Fields[prefix + nameof(ExpenseItem.Currency)] = item.Currency;
                record.Fields[prefix + nameof(ExpenseItem.Justification)] = item.Justification;
                record.Fields[prefix + nameof(ExpenseItem.Status)] = item.Status.ToString();
            }
        }
    }

    public async Task AnonymizeAsync(PersonalDataAnonymizeContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var report in await _reports.ListByUsersAsync(context.Subject.UserIds, cancellationToken))
        {
            report.UserName = context.ReplaceName(report.UserName);
            report.Title = context.Scrub(report.Title);
            report.RejectionReason = context.Scrub(report.RejectionReason);

            foreach (var item in report.Items)
            {
                item.Description = null;
                item.Justification = null;
            }

            await _reports.UpdateAsync(report, cancellationToken);
            context.Result.Count(ExpensesConstants.RecordKinds.ExpenseReport);
        }
    }
}
