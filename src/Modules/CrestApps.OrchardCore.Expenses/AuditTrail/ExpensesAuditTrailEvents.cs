using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.Expenses.AuditTrail;

/// <summary>
/// The Audit Trail events of Expenses: an expense report added, changed or removed, and
/// its submission, approval, rejection and reimbursement.
/// </summary>
internal sealed class ExpensesAuditTrailEvents : IConfigureOptions<AuditTrailOptions>
{
    public const string CategoryName = "Expenses";
    public const string Created = "ExpenseReportCreated";
    public const string Updated = "ExpenseReportUpdated";
    public const string Deleted = "ExpenseReportDeleted";
    public const string Submitted = "ExpenseReportSubmitted";
    public const string Approved = "ExpenseReportApproved";
    public const string Rejected = "ExpenseReportRejected";
    public const string Reimbursed = "ExpenseReportReimbursed";

    public void Configure(AuditTrailOptions options)
    {
        options.For<ExpensesAuditTrailEvents>(CategoryName, S => S["Expenses"])
            .WithEvent(Created, S => S["Expense report added"], S => S["Someone started an expense report."], enableByDefault: true)
            .WithEvent(Updated, S => S["Expense report changed"], S => S["An expense report or its expenses changed."], enableByDefault: true)
            .WithEvent(Deleted, S => S["Expense report removed"], S => S["Someone removed an expense report."], enableByDefault: true)
            .WithEvent(Submitted, S => S["Expense report submitted"], S => S["An expense report was submitted for approval."], enableByDefault: true)
            .WithEvent(Approved, S => S["Expense report approved"], S => S["An expense report was approved."], enableByDefault: true)
            .WithEvent(Rejected, S => S["Expense report rejected"], S => S["An expense report was rejected."], enableByDefault: true)
            .WithEvent(Reimbursed, S => S["Expense report reimbursed"], S => S["An expense report was marked reimbursed."], enableByDefault: true);
    }
}
