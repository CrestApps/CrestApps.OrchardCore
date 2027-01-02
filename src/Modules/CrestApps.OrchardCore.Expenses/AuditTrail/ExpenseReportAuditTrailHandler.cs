using System.Security.Claims;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using Microsoft.AspNetCore.Http;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.Expenses.AuditTrail;

/// <summary>
/// Writes expense report changes to the Audit Trail.
/// </summary>
internal sealed class ExpenseReportAuditTrailHandler : CatalogEntryHandlerBase<ExpenseReport>, IExpenseObserver
{
    private readonly IAuditTrailManager _auditTrailManager;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public ExpenseReportAuditTrailHandler(IAuditTrailManager auditTrailManager, IHttpContextAccessor httpContextAccessor)
    {
        _auditTrailManager = auditTrailManager;
        _httpContextAccessor = httpContextAccessor;
    }

    public override Task CreatedAsync(CreatedContext<ExpenseReport> context, CancellationToken cancellationToken = default)
        => RecordAsync(ExpensesAuditTrailEvents.Created, context.Model);

    public override Task UpdatedAsync(UpdatedContext<ExpenseReport> context, CancellationToken cancellationToken = default)
        => RecordAsync(ExpensesAuditTrailEvents.Updated, context.Model);

    public override Task DeletedAsync(DeletedContext<ExpenseReport> context, CancellationToken cancellationToken = default)
        => RecordAsync(ExpensesAuditTrailEvents.Deleted, context.Model);

    public Task OnSubmittedAsync(ExpenseReport report, CancellationToken cancellationToken = default)
        => RecordAsync(ExpensesAuditTrailEvents.Submitted, report);

    public Task OnApprovedAsync(ExpenseReport report, CancellationToken cancellationToken = default)
        => RecordAsync(ExpensesAuditTrailEvents.Approved, report);

    public Task OnRejectedAsync(ExpenseReport report, CancellationToken cancellationToken = default)
        => RecordAsync(ExpensesAuditTrailEvents.Rejected, report, report.RejectionReason);

    public Task OnReimbursedAsync(ExpenseReport report, CancellationToken cancellationToken = default)
        => RecordAsync(ExpensesAuditTrailEvents.Reimbursed, report, report.ReimbursementReference);

    private Task RecordAsync(string name, ExpenseReport report, string detail = null)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        return _auditTrailManager.RecordEventAsync(new AuditTrailContext<ExpenseReportAuditData>(
            name,
            ExpensesAuditTrailEvents.CategoryName,
            report.ItemId,
            userId: user?.FindFirstValue(ClaimTypes.NameIdentifier),
            userName: user?.Identity?.Name,
            new ExpenseReportAuditData
            {
                Number = report.Number,
                Title = report.Title,
                OwnerUserId = report.UserId,
                Status = report.Status.ToString(),
                Currency = report.Currency,
                Total = report.Total,
                DecidedBy = report.DecidedBy,
                Detail = detail,
            }));
    }
}
