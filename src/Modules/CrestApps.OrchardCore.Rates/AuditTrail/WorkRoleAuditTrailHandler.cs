using System.Security.Claims;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Rates.Models;
using Microsoft.AspNetCore.Http;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.Rates.AuditTrail;

/// <summary>
/// Writes work role changes to the Audit Trail.
/// </summary>
internal sealed class WorkRoleAuditTrailHandler : CatalogEntryHandlerBase<WorkRole>
{
    private readonly IAuditTrailManager _auditTrailManager;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public WorkRoleAuditTrailHandler(IAuditTrailManager auditTrailManager, IHttpContextAccessor httpContextAccessor)
    {
        _auditTrailManager = auditTrailManager;
        _httpContextAccessor = httpContextAccessor;
    }

    public override Task CreatedAsync(CreatedContext<WorkRole> context, CancellationToken cancellationToken = default)
        => RecordAsync(RatesAuditTrailEvents.WorkRoleCreated, context.Model);

    public override Task UpdatedAsync(UpdatedContext<WorkRole> context, CancellationToken cancellationToken = default)
        => RecordAsync(RatesAuditTrailEvents.WorkRoleUpdated, context.Model);

    public override Task DeletedAsync(DeletedContext<WorkRole> context, CancellationToken cancellationToken = default)
        => RecordAsync(RatesAuditTrailEvents.WorkRoleDeleted, context.Model);

    private Task RecordAsync(string name, WorkRole role)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        return _auditTrailManager.RecordEventAsync(new AuditTrailContext<WorkRoleAuditData>(
            name,
            RatesAuditTrailEvents.CategoryName,
            role.ItemId,
            userId: user?.FindFirstValue(ClaimTypes.NameIdentifier),
            userName: user?.Identity?.Name,
            new WorkRoleAuditData
            {
                Code = role.Code,
                Name = role.Name,
                Active = role.Active,
            }));
    }
}
