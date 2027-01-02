using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.Users.AccessReview;

/// <summary>
/// Writes a security configuration change to the Audit Trail as the signed-in user.
/// </summary>
internal sealed class SecurityConfigurationAuditTrailRecorder
{
    private readonly IAuditTrailManager _auditTrailManager;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public SecurityConfigurationAuditTrailRecorder(IAuditTrailManager auditTrailManager, IHttpContextAccessor httpContextAccessor)
    {
        _auditTrailManager = auditTrailManager;
        _httpContextAccessor = httpContextAccessor;
    }

    public Task RecordAsync(string name, string subject, IList<string> permissions = null)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        return _auditTrailManager.RecordEventAsync(new AuditTrailContext<SecurityConfigurationAuditData>(
            name,
            SecurityConfigurationAuditTrailEvents.CategoryName,
            subject,
            userId: user?.FindFirstValue(ClaimTypes.NameIdentifier),
            userName: user?.Identity?.Name,
            new SecurityConfigurationAuditData { Name = subject, Permissions = permissions }));
    }
}
