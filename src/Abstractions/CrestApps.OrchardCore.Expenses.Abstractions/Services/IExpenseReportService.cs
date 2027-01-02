using System.Security.Claims;
using CrestApps.OrchardCore.Expenses.Models;

namespace CrestApps.OrchardCore.Expenses.Services;

/// <summary>
/// Writes, submits and decides expense reports (plan M14 F). Every change runs under the report's lock and re-reads it;
/// observers hear after the change is saved.
/// </summary>
public interface IExpenseReportService
{
    /// <summary>
    /// Finds a report.
    /// </summary>
    /// <param name="reportId">The report.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The report, or <see langword="null"/>.</returns>
    Task<ExpenseReport> FindAsync(string reportId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Starts a draft report for a person, numbered.
    /// </summary>
    /// <param name="userId">The person's user id.</param>
    /// <param name="userName">The person's name.</param>
    /// <param name="title">The title.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The report.</returns>
    Task<ExpenseResult> CreateAsync(string userId, string userName, string title, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds an item to a draft or rejected report, or changes one (matched by <see cref="ExpenseItem.Id"/>): the
    /// category, currency conversion on the item's day, mileage or per-diem pricing, policy findings and the duplicate
    /// warning are worked out again.
    /// </summary>
    /// <param name="reportId">The report.</param>
    /// <param name="item">The item.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The report, or why the item can't be saved.</returns>
    Task<ExpenseResult> SaveItemAsync(string reportId, ExpenseItem item, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes an item of a draft or rejected report.
    /// </summary>
    /// <param name="reportId">The report.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The report, or why it can't be removed.</returns>
    Task<ExpenseResult> RemoveItemAsync(string reportId, string itemId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Submits a report for approval: refused without items, or with an item outside policy that has no justification;
    /// Approvals is asked for a decision.
    /// </summary>
    /// <param name="reportId">The report.</param>
    /// <param name="requester">Who submits.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The report, or why it can't be submitted.</returns>
    Task<ExpenseResult> SubmitAsync(string reportId, ClaimsPrincipal requester, CancellationToken cancellationToken = default);

    /// <summary>
    /// Approves a submitted report, with the items not named in <paramref name="rejectedItemIds"/>: its outputs (billable
    /// items, project costs, reimbursement) follow from it, once. Refused while the report's approval request is pending:
    /// Approvals decides it then.
    /// </summary>
    /// <param name="reportId">The report.</param>
    /// <param name="decidedBy">Who approved.</param>
    /// <param name="rejectedItemIds">Items rejected while the report is approved.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The report, or why it can't be approved.</returns>
    Task<ExpenseResult> ApproveAsync(string reportId, string decidedBy, IReadOnlyCollection<string> rejectedItemIds = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Rejects a submitted report; its person may change and submit it again. Refused while the report's approval request
    /// is pending: Approvals decides it then.
    /// </summary>
    /// <param name="reportId">The report.</param>
    /// <param name="decidedBy">Who rejected.</param>
    /// <param name="reason">Why.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The report, or why it can't be rejected.</returns>
    Task<ExpenseResult> RejectAsync(string reportId, string decidedBy, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns a submitted report to a draft, so its person can change and submit it again and nobody decides it
    /// meanwhile. Refused when the report was decided, or submitted again since.
    /// </summary>
    /// <param name="reportId">The report.</param>
    /// <param name="submittedUtc">When the submission that is withdrawn was made (<see cref="ExpenseReport.SubmittedUtc"/>), to the second, or <see langword="null"/> for the one that waits.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The report, or why it can't be withdrawn.</returns>
    Task<ExpenseResult> WithdrawAsync(string reportId, DateTime? submittedUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records that approved reports were paid back.
    /// </summary>
    /// <param name="reportIds">The reports.</param>
    /// <param name="reference">The payment, export or pay run.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The reports marked.</returns>
    Task<IReadOnlyList<ExpenseReport>> MarkReimbursedAsync(IReadOnlyCollection<string> reportIds, string reference, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records the billable items made for the approved expenses of a report, by expense id, so each is billed once.
    /// </summary>
    /// <param name="reportId">The report's id.</param>
    /// <param name="billableItemIds">The billable item of each expense, by the expense's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What happened.</returns>
    Task<ExpenseResult> RecordBillableItemsAsync(string reportId, IReadOnlyDictionary<string, string> billableItemIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records that payroll took an approved report's reimbursement (the report is reimbursed by it), or that the pay run
    /// that took it was voided (the report is approved and waiting again).
    /// </summary>
    /// <param name="reportId">The report's id.</param>
    /// <param name="consumerId">The pay run or export that took it.</param>
    /// <param name="taken">Whether it is taken, or given back.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What happened.</returns>
    Task<ExpenseResult> SetPayrollConsumerAsync(string reportId, string consumerId, bool taken, CancellationToken cancellationToken = default);
}
