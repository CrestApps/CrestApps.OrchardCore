using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.ExchangeRates.Services;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.YesSql.Core.Locking;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Expenses.Core.Services;

/// <summary>
/// The life cycle of expense reports (plan M14 F): a draft is written item by item (priced, converted on each item's
/// day, checked against policy and for duplicates), submitted, then approved (whole or with some items rejected) or
/// rejected, then reimbursed. Every change runs under the report's lock, re-reads it and saves it once; observers hear
/// after the save.
/// </summary>
public sealed class DefaultExpenseReportService : IExpenseReportService
{
    private const string LockPrefix = "EXPENSE_REPORT_";

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(1);

    private readonly ExpenseReportStore _reports;
    private readonly ICatalogManager<ExpenseReport> _manager;
    private readonly ExpenseCategoryStore _categories;
    private readonly MileageRateStore _mileageRates;
    private readonly IExpensePolicyEvaluator _policyEvaluator;
    private readonly IExchangeRateService _exchangeRates;
    private readonly INumberSeries _numbers;
    private readonly IDistributedLock _locks;
    private readonly ISession _session;
    private readonly ISiteService _siteService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IClock _clock;
    private readonly IEnumerable<IExpenseObserver> _observers;
    private readonly IApprovalRequestManager _approvalRequests;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultExpenseReportService"/> class.
    /// </summary>
    public DefaultExpenseReportService(
        ExpenseReportStore reports,
        ICatalogManager<ExpenseReport> manager,
        ExpenseCategoryStore categories,
        MileageRateStore mileageRates,
        IExpensePolicyEvaluator policyEvaluator,
        IExchangeRateService exchangeRates,
        INumberSeries numbers,
        IDistributedLock locks,
        ISession session,
        ISiteService siteService,
        IHttpContextAccessor httpContextAccessor,
        IClock clock,
        IEnumerable<IExpenseObserver> observers,
        IEnumerable<IApprovalRequestManager> approvalRequests,
        IStringLocalizer<DefaultExpenseReportService> stringLocalizer)
    {
        _reports = reports;
        _manager = manager;
        _categories = categories;
        _mileageRates = mileageRates;
        _policyEvaluator = policyEvaluator;
        _exchangeRates = exchangeRates;
        _numbers = numbers;
        _locks = locks;
        _session = session;
        _siteService = siteService;
        _httpContextAccessor = httpContextAccessor;
        _clock = clock;
        _observers = observers;

        // Registered only when Approvals is on.
        _approvalRequests = approvalRequests.LastOrDefault();
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<ExpenseReport> FindAsync(string reportId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(reportId) ? null : await _reports.FindByIdAsync(reportId, cancellationToken);

    /// <inheritdoc/>
    public async Task<ExpenseResult> CreateAsync(string userId, string userName, string title, CancellationToken cancellationToken = default)
    {
        var result = new ExpenseResult();

        if (string.IsNullOrEmpty(userId))
        {
            return result.Fail(S["An expense report needs the person who spent the money."]);
        }

        var report = new ExpenseReport
        {
            ItemId = IdGenerator.GenerateId(),
            UserId = userId,
            UserName = userName,
            Title = string.IsNullOrWhiteSpace(title) ? S["Expenses"].Value : title.Trim(),
            Status = ExpenseReportStatus.Draft,
            Currency = await _exchangeRates.GetBaseCurrencyAsync(cancellationToken),
            Number = (await _numbers.NextAsync(ExpensesConstants.ReportNumberSeries, null, cancellationToken)).Text,
        };

        var validation = await _manager.ValidateAsync(report, cancellationToken);

        if (!validation.Succeeded)
        {
            foreach (var error in validation.Errors)
            {
                result.Fail(error.ErrorMessage);
            }

            return result;
        }

        await _manager.CreateAsync(report, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        result.Report = report;

        foreach (var observer in _observers)
        {
            await observer.OnChangedAsync(report, "Created", cancellationToken);
        }

        return result;
    }

    /// <inheritdoc/>
    public Task<ExpenseResult> SaveItemAsync(string reportId, ExpenseItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        return ChangeAsync(reportId, [ExpenseReportStatus.Draft, ExpenseReportStatus.Rejected], async (report, result) =>
        {
            if (await _categories.FindByIdAsync(item.CategoryId, cancellationToken) is not { } category || !category.Enabled)
            {
                result.Fail(S["Choose a category."]);

                return;
            }

            if (item.Date == default)
            {
                result.Fail(S["Enter the day of the expense."]);

                return;
            }

            item.Id ??= IdGenerator.GenerateId();
            item.CategoryName = category.Name;
            item.Description = item.Description?.Trim();
            item.Merchant = string.IsNullOrWhiteSpace(item.Merchant) ? null : item.Merchant.Trim();
            item.Currency = string.IsNullOrWhiteSpace(item.Currency) ? report.Currency : item.Currency.Trim().ToUpperInvariant();
            item.Justification = string.IsNullOrWhiteSpace(item.Justification) ? null : item.Justification.Trim();
            item.Status = ExpenseItemStatus.Pending;

            var mileageRate = category.Kind == ExpenseCategoryKind.Mileage ? await _mileageRates.FindEffectiveAsync(item.Date, cancellationToken) : null;

            var baseCurrency = category.Kind == ExpenseCategoryKind.PerDiem ? await _exchangeRates.GetBaseCurrencyAsync(cancellationToken) ?? report.Currency : null;

            if (!ExpenseCalculator.Price(item, category, mileageRate, baseCurrency))
            {
                result.Fail(category.Kind == ExpenseCategoryKind.Mileage && mileageRate is null
                    ? S["No mileage rate is in effect on {0}.", item.Date.ToString("d", System.Globalization.CultureInfo.CurrentCulture)]
                    : S["Enter how many {0} the expense covers.", category.Kind == ExpenseCategoryKind.Mileage ? mileageRate.Unit : S["days"].Value]);

                return;
            }

            if (string.IsNullOrEmpty(item.Currency))
            {
                result.Fail(S["Enter the currency of the expense."]);

                return;
            }

            if (item.Billable && string.IsNullOrEmpty(item.AccountId) && string.IsNullOrEmpty(item.AgreementId) && string.IsNullOrEmpty(item.ProjectId))
            {
                result.Fail(S["Choose the customer, agreement or project a billable expense is billed to."]);

                return;
            }

            report.Currency ??= item.Currency;

            // Converted on the day of the expense, not the day it is entered or approved (plan M14 D rule 4).
            if (await _exchangeRates.GetRateAsync(item.Currency, report.Currency, item.Date, cancellationToken) is not { } quote)
            {
                result.Fail(S["No exchange rate from {0} to {1} is known on {2}.", item.Currency, report.Currency, item.Date.ToString("d", System.Globalization.CultureInfo.CurrentCulture)]);

                return;
            }

            ExpenseCalculator.Convert(item, quote.Rate, report.Currency);

            var index = report.Items.FindIndex(existing => string.Equals(existing.Id, item.Id, StringComparison.Ordinal));

            if (index >= 0)
            {
                // What the person can't set is kept.
                var existing = report.Items[index];
                item.ReceiptAttachmentId ??= existing.ReceiptAttachmentId;
                item.BillableItemId = existing.BillableItemId;
                report.Items[index] = item;
            }
            else
            {
                item.BillableItemId = null;
                report.Items.Add(item);
            }

            item.PolicyFlags = [.. await _policyEvaluator.EvaluateAsync(report, item, RolesOf(report), cancellationToken)];

            var settings = await _siteService.GetSettingsAsync<ExpenseSettings>();
            var window = Math.Max(0, settings.DuplicateWindowDays);
            var nearby = await _reports.ListItemsByDaysAsync(report.UserId, item.Date.AddDays(-window), item.Date.AddDays(window), cancellationToken);
            item.PossibleDuplicateOf = ExpenseCalculator.FindDuplicate(item, report.ItemId, report.Items, nearby, window);
        }, null, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<ExpenseResult> RemoveItemAsync(string reportId, string itemId, CancellationToken cancellationToken = default)
        => ChangeAsync(reportId, [ExpenseReportStatus.Draft, ExpenseReportStatus.Rejected], (report, result) =>
        {
            if (report.Items.RemoveAll(item => string.Equals(item.Id, itemId, StringComparison.Ordinal)) == 0)
            {
                result.Fail(S["The expense isn't on the report."]);
            }

            return Task.CompletedTask;
        }, null, cancellationToken);

    /// <inheritdoc/>
    public Task<ExpenseResult> SubmitAsync(string reportId, ClaimsPrincipal requester, CancellationToken cancellationToken = default)
        => ChangeAsync(reportId, [ExpenseReportStatus.Draft, ExpenseReportStatus.Rejected], async (report, result) =>
        {
            if (report.Items.Count == 0)
            {
                result.Fail(S["Add at least one expense before submitting."]);

                return;
            }

            var roles = RolesOf(report, requester);

            foreach (var item in report.Items)
            {
                item.Status = ExpenseItemStatus.Pending;
                item.PolicyFlags = [.. await _policyEvaluator.EvaluateAsync(report, item, roles, cancellationToken)];

                // Outside policy is allowed, but only with a reason the approver reads (plan M14 D rule 1).
                if (item.PolicyFlags.Count > 0 && string.IsNullOrEmpty(item.Justification))
                {
                    result.Fail(S["Explain why the expense '{0}' on {1} is outside policy.", item.Description ?? item.CategoryName, item.Date.ToString("d", System.Globalization.CultureInfo.CurrentCulture)]);
                }
            }

            if (!result.Succeeded)
            {
                return;
            }

            report.Status = ExpenseReportStatus.Submitted;
            report.SubmittedUtc = _clock.UtcNow;
            report.DecidedUtc = null;
            report.DecidedBy = null;
            report.RejectionReason = null;
        }, (observer, report) => observer.OnSubmittedAsync(report, cancellationToken), cancellationToken);

    /// <inheritdoc/>
    public Task<ExpenseResult> ApproveAsync(string reportId, string decidedBy, IReadOnlyCollection<string> rejectedItemIds = null, CancellationToken cancellationToken = default)
    {
        var rejected = new HashSet<string>(rejectedItemIds ?? [], StringComparer.Ordinal);
        var allRejected = false;

        return ChangeAsync(reportId, [ExpenseReportStatus.Submitted], async (report, result) =>
        {
            if (await WaitsInApprovalsAsync(report, cancellationToken))
            {
                result.Fail(S["The report is waiting in Approvals. Decide it on its approval request."]);

                return;
            }

            foreach (var item in report.Items)
            {
                item.Status = rejected.Contains(item.Id) ? ExpenseItemStatus.Rejected : ExpenseItemStatus.Approved;
            }

            report.DecidedUtc = _clock.UtcNow;
            report.DecidedBy = decidedBy;

            if (report.Items.All(item => item.Status == ExpenseItemStatus.Rejected))
            {
                allRejected = true;
                report.Status = ExpenseReportStatus.Rejected;
                report.RejectionReason = S["Every expense was rejected."];
            }
            else
            {
                report.Status = ExpenseReportStatus.Approved;
            }
        }, (observer, report) => allRejected ? observer.OnRejectedAsync(report, cancellationToken) : observer.OnApprovedAsync(report, cancellationToken), cancellationToken);
    }

    /// <inheritdoc/>
    public Task<ExpenseResult> RejectAsync(string reportId, string decidedBy, string reason, CancellationToken cancellationToken = default)
        => ChangeAsync(reportId, [ExpenseReportStatus.Submitted], async (report, result) =>
        {
            if (await WaitsInApprovalsAsync(report, cancellationToken))
            {
                result.Fail(S["The report is waiting in Approvals. Decide it on its approval request."]);

                return;
            }

            report.Status = ExpenseReportStatus.Rejected;
            report.DecidedUtc = _clock.UtcNow;
            report.DecidedBy = decidedBy;
            report.RejectionReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

            foreach (var item in report.Items)
            {
                item.Status = ExpenseItemStatus.Pending;
            }
        }, (observer, report) => observer.OnRejectedAsync(report, cancellationToken), cancellationToken);

    /// <inheritdoc/>
    public Task<ExpenseResult> WithdrawAsync(string reportId, DateTime? submittedUtc, CancellationToken cancellationToken = default)
        => ChangeAsync(reportId, [ExpenseReportStatus.Submitted], async (report, result) =>
        {
            // A report is stored to the whole second, and the submission may have been read before it was stored. A request
            // that is pending now is about a newer submission, or its withdrawal wasn't saved.
            if ((submittedUtc is { } submitted && report.SubmittedUtc?.Ticks / TimeSpan.TicksPerSecond != submitted.Ticks / TimeSpan.TicksPerSecond)
                || await WaitsInApprovalsAsync(report, cancellationToken))
            {
                result.Fail(S["The expense report was submitted again since, so it isn't withdrawn."]);

                return;
            }

            report.Status = ExpenseReportStatus.Draft;
            report.SubmittedUtc = null;
        }, null, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ExpenseReport>> MarkReimbursedAsync(IReadOnlyCollection<string> reportIds, string reference, CancellationToken cancellationToken = default)
    {
        var marked = new List<ExpenseReport>();

        foreach (var reportId in (reportIds ?? []).Distinct(StringComparer.Ordinal))
        {
            var outcome = await ChangeAsync(reportId, [ExpenseReportStatus.Approved], (report, _) =>
            {
                report.Status = ExpenseReportStatus.Reimbursed;
                report.ReimbursedUtc = _clock.UtcNow;
                report.ReimbursementReference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();

                return Task.CompletedTask;
            }, (observer, report) => observer.OnReimbursedAsync(report, cancellationToken), cancellationToken);

            if (outcome.Succeeded)
            {
                marked.Add(outcome.Report);
            }
        }

        return marked;
    }

    /// <inheritdoc/>
    public Task<ExpenseResult> RecordBillableItemsAsync(string reportId, IReadOnlyDictionary<string, string> billableItemIds, CancellationToken cancellationToken = default)
        => ChangeAsync(reportId, [ExpenseReportStatus.Approved, ExpenseReportStatus.Reimbursed], (report, result) =>
        {
            foreach (var item in report.Items)
            {
                if (billableItemIds is not null && billableItemIds.TryGetValue(item.Id ?? string.Empty, out var billableItemId) && string.IsNullOrEmpty(item.BillableItemId))
                {
                    item.BillableItemId = billableItemId;
                }
            }

            return Task.CompletedTask;
        }, null, cancellationToken);

    /// <inheritdoc/>
    public Task<ExpenseResult> SetPayrollConsumerAsync(string reportId, string consumerId, bool taken, CancellationToken cancellationToken = default)
    {
        var reimbursed = false;

        return ChangeAsync(reportId, taken ? [ExpenseReportStatus.Approved, ExpenseReportStatus.Reimbursed] : [ExpenseReportStatus.Reimbursed, ExpenseReportStatus.Approved], (report, result) =>
        {
            if (taken)
            {
                if (report.Status == ExpenseReportStatus.Reimbursed && !string.Equals(report.PayInputConsumerId, consumerId, StringComparison.Ordinal))
                {
                    result.Fail(S["The expense report is reimbursed already."]);

                    return Task.CompletedTask;
                }

                reimbursed = report.Status == ExpenseReportStatus.Approved;
                report.PayInputConsumerId = consumerId;
                report.Status = ExpenseReportStatus.Reimbursed;
                report.ReimbursedUtc ??= _clock.UtcNow;
                report.ReimbursementReference = S["Payroll"].Value;
            }
            else if (string.Equals(report.PayInputConsumerId, consumerId, StringComparison.Ordinal))
            {
                // A voided pay run gives the reimbursement back: it is owed again.
                report.PayInputConsumerId = null;
                report.Status = ExpenseReportStatus.Approved;
                report.ReimbursedUtc = null;
                report.ReimbursementReference = null;
            }

            return Task.CompletedTask;
        }, (observer, report) => reimbursed ? observer.OnReimbursedAsync(report, cancellationToken) : Task.CompletedTask, cancellationToken);
    }

    // Each change runs under the report's lock, reads the report as the database holds it now (not the copy this session
    // may have read before the lock), and is committed before the lock is released; observers hear after.
    private async Task<ExpenseResult> ChangeAsync(
        string reportId,
        ExpenseReportStatus[] from,
        Func<ExpenseReport, ExpenseResult, Task> change,
        Func<IExpenseObserver, ExpenseReport, Task> notify,
        CancellationToken cancellationToken)
    {
        var result = new ExpenseResult();

        if (string.IsNullOrEmpty(reportId))
        {
            return result.Fail(S["The expense report wasn't found."]);
        }

        var changed = await _session.ChangeLockedAsync(_locks, [LockPrefix + reportId], _lockTimeout, _lockExpiration, async work =>
        {
            if (await work.ReadFreshAsync(() => _reports.FindByIdAsync(reportId, cancellationToken).AsTask(), ExpensesConstants.CollectionName) is not { } report)
            {
                return result.Fail(S["The expense report wasn't found."]);
            }

            report.Items ??= [];

            if (!from.Contains(report.Status))
            {
                return result.Fail(S["The expense report is {0}, so it can't be changed that way.", report.Status.ToString()]);
            }

            await change(report, result);

            if (!result.Succeeded)
            {
                return result;
            }

            var validation = await _manager.ValidateAsync(report, cancellationToken);

            if (!validation.Succeeded)
            {
                foreach (var error in validation.Errors)
                {
                    result.Fail(error.ErrorMessage);
                }

                return result;
            }

            await _manager.UpdateAsync(report, null, cancellationToken);

            result.Report = report;

            return result;
        }, cancellationToken);

        if (!changed.Locked)
        {
            return result.Fail(S["The expense report is being changed by someone else. Try again in a moment."]);
        }

        if (!result.Succeeded)
        {
            return result;
        }

        foreach (var observer in _observers)
        {
            await observer.OnChangedAsync(result.Report, "Updated", cancellationToken);

            if (notify is not null)
            {
                await notify(observer, result.Report);
            }
        }

        return result;
    }

    // A report waiting in Approvals is decided there, stage by stage: the page, a workflow or other code that decided it
    // here would skip the stages left. An approval that is decided is no longer pending when it moves the report.
    private async Task<bool> WaitsInApprovalsAsync(ExpenseReport report, CancellationToken cancellationToken)
        => _approvalRequests is not null
            && await _approvalRequests.FindPendingAsync(ExpensesConstants.ApprovalTypes.ExpenseReport, report.ItemId, cancellationToken: cancellationToken) is not null;

    // Policies for a role apply when the report's own person is the one signed in; the roles of someone else, such
    // as an administrator entering on their behalf, never widen or narrow them.
    private string[] RolesOf(ExpenseReport report, ClaimsPrincipal user = null)
    {
        user ??= _httpContextAccessor.HttpContext?.User;

        if (user is null || !string.Equals(user.FindFirstValue(ClaimTypes.NameIdentifier), report.UserId, StringComparison.Ordinal))
        {
            return [];
        }

        return [.. user.FindAll(ClaimTypes.Role).Select(claim => claim.Value)];
    }
}
