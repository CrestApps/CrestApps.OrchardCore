using System.Security.Claims;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using Microsoft.AspNetCore.Http;
using OrchardCore;

namespace CrestApps.OrchardCore.SiteBackups.Services;

/// <summary>
/// Records in the activity log of the child tenants who restored a site, let it work again, or removed a kept copy.
/// </summary>
public sealed class SiteRestoreAudit
{
    private readonly HierarchyAuditLog _auditLog;
    private readonly IClientIPAddressAccessor _addresses;
    private readonly IHttpContextAccessor _httpContextAccessor;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteRestoreAudit"/> class.
    /// </summary>
    /// <param name="auditLog">The activity log of the child tenants.</param>
    /// <param name="addresses">Reads the address of the person.</param>
    /// <param name="httpContextAccessor">Reads who the person is.</param>
    public SiteRestoreAudit(
        HierarchyAuditLog auditLog,
        IClientIPAddressAccessor addresses,
        IHttpContextAccessor httpContextAccessor)
    {
        _auditLog = auditLog;
        _addresses = addresses;
        _httpContextAccessor = httpContextAccessor;
    }

    /// <summary>
    /// Records what the signed-in person did.
    /// </summary>
    /// <param name="name">The name of the event.</param>
    /// <param name="site">The site.</param>
    /// <param name="details">More about it, or <see langword="null"/>.</param>
    /// <returns>A task that ends when it is recorded.</returns>
    public async Task RecordAsync(string name, SiteBackupSubject site, string details)
    {
        ArgumentNullException.ThrowIfNull(site);

        var user = _httpContextAccessor.HttpContext?.User;

        await _auditLog.RecordAsync(new HierarchyAuditEvent
        {
            Name = name,
            ChildEntryId = site.SiteId,
            ChildDisplayName = site.Name,
            UserId = user?.FindFirstValue(ClaimTypes.NameIdentifier),
            UserName = user?.Identity?.Name,
            IpAddress = (await _addresses.GetIPAddressAsync())?.ToString(),
            Details = details,
        });
    }
}
