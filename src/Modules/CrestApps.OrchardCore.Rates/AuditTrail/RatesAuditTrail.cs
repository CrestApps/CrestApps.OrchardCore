using System.Security.Claims;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Rates.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.Rates.AuditTrail;

/// <summary>
/// The Audit Trail events of Rates: every change to a work role or a rate card.
/// </summary>
internal sealed class RatesAuditTrailEvents : IConfigureOptions<AuditTrailOptions>
{
    public const string CategoryName = "Rates";
    public const string WorkRoleCreated = "WorkRoleCreated";
    public const string WorkRoleUpdated = "WorkRoleUpdated";
    public const string WorkRoleDeleted = "WorkRoleDeleted";

    public void Configure(AuditTrailOptions options)
    {
        options.For<RatesAuditTrailEvents>(CategoryName, S => S["Rates"])
            .WithEvent(WorkRoleCreated, S => S["Work role added"], S => S["Someone added a work role."], enableByDefault: true)
            .WithEvent(WorkRoleUpdated, S => S["Work role changed"], S => S["Someone changed a work role."], enableByDefault: true)
            .WithEvent(WorkRoleDeleted, S => S["Work role removed"], S => S["Someone removed a work role."], enableByDefault: true);
    }
}

/// <summary>
/// What the Audit Trail keeps of a work role.
/// </summary>
public sealed class WorkRoleAuditData
{
    /// <summary>Gets or sets the code.</summary>
    public string Code { get; set; }

    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets whether the role can be chosen.</summary>
    public bool Active { get; set; }
}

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
