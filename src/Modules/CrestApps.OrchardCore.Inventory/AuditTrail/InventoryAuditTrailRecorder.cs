using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.Inventory.AuditTrail;

/// <summary>
/// Writes an inventory document event to the Audit Trail as the signed-in user.
/// </summary>
internal sealed class InventoryAuditTrailRecorder
{
    private readonly IAuditTrailManager _auditTrailManager;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public InventoryAuditTrailRecorder(IAuditTrailManager auditTrailManager, IHttpContextAccessor httpContextAccessor)
    {
        _auditTrailManager = auditTrailManager;
        _httpContextAccessor = httpContextAccessor;
    }

    public Task RecordAsync(string name, string itemId, InventoryDocumentAuditData data)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        return _auditTrailManager.RecordEventAsync(new AuditTrailContext<InventoryDocumentAuditData>(
            name,
            InventoryAuditTrailEvents.CategoryName,
            itemId,
            userId: user?.FindFirstValue(ClaimTypes.NameIdentifier),
            userName: user?.Identity?.Name,
            data));
    }
}
