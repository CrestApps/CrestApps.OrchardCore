using System.Security.Claims;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Expenses.AuditTrail;

/// <summary>
/// The Audit Trail events of Expenses (PSA lane hardening-2, gap G6): an expense report added, changed or removed, and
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

/// <summary>
/// What the Audit Trail keeps of an expense report event.
/// </summary>
public sealed class ExpenseReportAuditData
{
    /// <summary>Gets or sets the report's number.</summary>
    public string Number { get; set; }

    /// <summary>Gets or sets the report's title.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets the user whose report it is.</summary>
    public string OwnerUserId { get; set; }

    /// <summary>Gets or sets the report's status after the change.</summary>
    public string Status { get; set; }

    /// <summary>Gets or sets the report's currency.</summary>
    public string Currency { get; set; }

    /// <summary>Gets or sets the report's total, in its currency.</summary>
    public decimal Total { get; set; }

    /// <summary>Gets or sets who decided the report, for a decision.</summary>
    public string DecidedBy { get; set; }

    /// <summary>Gets or sets the reason of a rejection, or the reference of a reimbursement.</summary>
    public string Detail { get; set; }
}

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

/// <summary>
/// Records expense report changes in the Audit Trail when it is on.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.AuditTrail)]
public sealed class AuditTrailStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddTransient<IConfigureOptions<AuditTrailOptions>, ExpensesAuditTrailEvents>();
        services.TryAddScoped<ExpenseReportAuditTrailHandler>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<ExpenseReport>, ExpenseReportAuditTrailHandler>(serviceProvider => serviceProvider.GetRequiredService<ExpenseReportAuditTrailHandler>()));
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IExpenseObserver, ExpenseReportAuditTrailHandler>(serviceProvider => serviceProvider.GetRequiredService<ExpenseReportAuditTrailHandler>()));
    }
}
