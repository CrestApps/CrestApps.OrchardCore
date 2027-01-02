using System.Security.Claims;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using Microsoft.AspNetCore.Http;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.ResourcePlanning.AuditTrail;

/// <summary>
/// Writes allocation changes to the Audit Trail.
/// </summary>
internal sealed class AllocationAuditTrailHandler : CatalogEntryHandlerBase<Allocation>, IResourcePlanningObserver
{
    private readonly IAuditTrailManager _auditTrailManager;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public AllocationAuditTrailHandler(IAuditTrailManager auditTrailManager, IHttpContextAccessor httpContextAccessor)
    {
        _auditTrailManager = auditTrailManager;
        _httpContextAccessor = httpContextAccessor;
    }

    public override Task DeletedAsync(DeletedContext<Allocation> context, CancellationToken cancellationToken = default)
        => RecordAsync(ResourcePlanningAuditTrailEvents.Deleted, context.Model);

    public Task AllocationBookedAsync(Allocation allocation, CancellationToken cancellationToken = default)
        => RecordAsync(ResourcePlanningAuditTrailEvents.Booked, allocation, allocation.OverrideReason);

    public Task AllocationChangedAsync(Allocation allocation, Allocation previous, CancellationToken cancellationToken = default)
        => RecordAsync(ResourcePlanningAuditTrailEvents.Changed, allocation, Describe(allocation, previous));

    public Task AllocationReleasedAsync(Allocation allocation, CancellationToken cancellationToken = default)
        => RecordAsync(ResourcePlanningAuditTrailEvents.Released, allocation, allocation.ReleaseReason);

    // What changed, from what it was: the dates, the minutes, the kind and an override's reason.
    private static string Describe(Allocation allocation, Allocation previous)
    {
        if (previous is null)
        {
            return allocation.OverrideReason;
        }

        var changes = new List<string>();

        if (previous.StartDate != allocation.StartDate || previous.EndDate != allocation.EndDate)
        {
            changes.Add($"Dates {previous.StartDate:yyyy-MM-dd}..{previous.EndDate:yyyy-MM-dd} -> {allocation.StartDate:yyyy-MM-dd}..{allocation.EndDate:yyyy-MM-dd}");
        }

        if (previous.MinutesPerDay != allocation.MinutesPerDay || previous.TotalMinutes != allocation.TotalMinutes)
        {
            changes.Add($"Minutes {Minutes(previous)} -> {Minutes(allocation)}");
        }

        if (previous.Kind != allocation.Kind)
        {
            changes.Add($"Kind {previous.Kind} -> {allocation.Kind}");
        }

        if (previous.StaffMemberId != allocation.StaffMemberId)
        {
            changes.Add($"Person {previous.StaffMemberId} -> {allocation.StaffMemberId}");
        }

        if (!string.IsNullOrEmpty(allocation.OverrideReason) && allocation.OverrideReason != previous.OverrideReason)
        {
            changes.Add($"Override: {allocation.OverrideReason}");
        }

        return changes.Count == 0 ? null : string.Join("; ", changes);
    }

    private static string Minutes(Allocation allocation)
        => allocation.MinutesPerDay is { } perDay ? $"{perDay}/day" : allocation.TotalMinutes is { } total ? $"{total} total" : null;

    private Task RecordAsync(string name, Allocation allocation, string detail = null)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        return _auditTrailManager.RecordEventAsync(new AuditTrailContext<AllocationAuditData>(
            name,
            ResourcePlanningAuditTrailEvents.CategoryName,
            allocation.ItemId,
            userId: user?.FindFirstValue(ClaimTypes.NameIdentifier),
            userName: user?.Identity?.Name,
            new AllocationAuditData
            {
                WorkItem = allocation.WorkItem.ToString(),
                StaffMemberId = allocation.StaffMemberId,
                WorkRoleId = allocation.WorkRoleId,
                StartDate = allocation.StartDate,
                EndDate = allocation.EndDate,
                Minutes = Minutes(allocation),
                Kind = allocation.Kind.ToString(),
                Status = allocation.Status.ToString(),
                Detail = detail,
            }));
    }
}
