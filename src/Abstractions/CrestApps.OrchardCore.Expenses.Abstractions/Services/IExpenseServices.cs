using System.Security.Claims;
using CrestApps.OrchardCore.Expenses.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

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

/// <summary>
/// What a report command did.
/// </summary>
public sealed class ExpenseResult
{
    /// <summary>
    /// Gets or sets the report.
    /// </summary>
    public ExpenseReport Report { get; set; }

    /// <summary>
    /// Gets why the command was refused.
    /// </summary>
    public List<string> Errors { get; } = [];

    /// <summary>
    /// Gets whether it was done.
    /// </summary>
    public bool Succeeded => Errors.Count == 0;

    /// <summary>
    /// Refuses the command.
    /// </summary>
    /// <param name="error">Why.</param>
    /// <returns>This result.</returns>
    public ExpenseResult Fail(string error)
    {
        Errors.Add(error);

        return this;
    }
}

/// <summary>
/// Checks expense items against the expense policies (plan M14 D rule 1).
/// </summary>
public interface IExpensePolicyEvaluator
{
    /// <summary>
    /// Finds what is outside policy in an item: over the item or daily limit of its category, missing a receipt, or in a
    /// currency not allowed.
    /// </summary>
    /// <param name="report">The report the item is on, with its other items.</param>
    /// <param name="item">The item, with its converted amount.</param>
    /// <param name="roleNames">The roles of the report's person.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The findings, one of <see cref="ExpensesConstants.PolicyFlags"/> each; empty within policy.</returns>
    Task<IReadOnlyList<string>> EvaluateAsync(ExpenseReport report, ExpenseItem item, IReadOnlyCollection<string> roleNames, CancellationToken cancellationToken = default);
}

/// <summary>
/// Who sees which expense reports (R12): people see their own; <see cref="ExpensesPermissions.ViewAllExpenses"/> sees
/// all. Every list, data set, attachment access and output goes through it.
/// </summary>
public interface IExpenseAccessService
{
    /// <summary>
    /// Gets the reports a person may see.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The scope, or <see langword="null"/> when they may see none.</returns>
    Task<ExpenseScope> GetScopeAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets whether a person may see a report and its receipts.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="report">The report.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether they may.</returns>
    Task<bool> CanViewAsync(ClaimsPrincipal user, ExpenseReport report, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets whether a person may change a report: its own person while it is a draft or rejected.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="report">The report.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether they may.</returns>
    Task<bool> CanEditAsync(ClaimsPrincipal user, ExpenseReport report, CancellationToken cancellationToken = default);
}

/// <summary>
/// The expense reports a person may see.
/// </summary>
/// <param name="All">Whether they see every report.</param>
/// <param name="UserId">The only person whose reports they see, when not all.</param>
public sealed record ExpenseScope(bool All, string UserId);

/// <summary>
/// Hears about expense reports after each change is saved, such as to bill, cost or reimburse them, or to start
/// workflows. Register one with <c>services.AddExpenseObserver&lt;T&gt;()</c>.
/// </summary>
public interface IExpenseObserver
{
    /// <summary>
    /// Called after a report is created, changed or deleted.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <param name="change">Created, Updated or Deleted.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnChangedAsync(ExpenseReport report, string change, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after a report is submitted.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnSubmittedAsync(ExpenseReport report, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after a report is approved.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnApprovedAsync(ExpenseReport report, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after a report is rejected.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnRejectedAsync(ExpenseReport report, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after a report is marked reimbursed.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnReimbursedAsync(ExpenseReport report, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}

/// <summary>
/// Registers the extension points of Expenses.
/// </summary>
public static class ExpensesServiceCollectionExtensions
{
    /// <summary>
    /// Adds an expense observer.
    /// </summary>
    /// <typeparam name="TObserver">The observer.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddExpenseObserver<TObserver>(this IServiceCollection services)
        where TObserver : class, IExpenseObserver
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IExpenseObserver, TObserver>());

        return services;
    }
}
