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

    /// <summary>
    /// A rate card was added.
    /// </summary>
    public const string RateCardCreated = "RateCardCreated";

    /// <summary>
    /// A rate card was changed, activated or retired.
    /// </summary>
    public const string RateCardUpdated = "RateCardUpdated";

    /// <summary>
    /// A rate card was removed.
    /// </summary>
    public const string RateCardDeleted = "RateCardDeleted";

    public void Configure(AuditTrailOptions options)
    {
        options.For<RatesAuditTrailEvents>(CategoryName, S => S["Rates"])
            .WithEvent(WorkRoleCreated, S => S["Work role added"], S => S["Someone added a work role."], enableByDefault: true)
            .WithEvent(WorkRoleUpdated, S => S["Work role changed"], S => S["Someone changed a work role."], enableByDefault: true)
            .WithEvent(WorkRoleDeleted, S => S["Work role removed"], S => S["Someone removed a work role."], enableByDefault: true)
            .WithEvent(RateCardCreated, S => S["Rate card added"], S => S["Someone added a rate card."], enableByDefault: true)
            .WithEvent(RateCardUpdated, S => S["Rate card changed"], S => S["Someone changed, activated or retired a rate card."], enableByDefault: true)
            .WithEvent(RateCardDeleted, S => S["Rate card removed"], S => S["Someone removed a rate card."], enableByDefault: true);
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

/// <summary>
/// What the Audit Trail keeps of a rate card: its bill rates, never a cost.
/// </summary>
public sealed class RateCardAuditData
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the scope kind and record.
    /// </summary>
    public string Scope { get; set; }

    /// <summary>
    /// Gets or sets the currency.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the status.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets the first day.
    /// </summary>
    public DateOnly EffectiveFrom { get; set; }

    /// <summary>
    /// Gets or sets the last day.
    /// </summary>
    public DateOnly? EffectiveTo { get; set; }

    /// <summary>
    /// Gets or sets the default rate.
    /// </summary>
    public decimal? DefaultRate { get; set; }

    /// <summary>
    /// Gets or sets the rates.
    /// </summary>
    public IList<RateLine> Lines { get; set; } = [];
}

/// <summary>
/// Records rate cards added, changed, activated, retired and removed.
/// </summary>
internal sealed class RateCardAuditTrailHandler : CatalogEntryHandlerBase<RateCard>
{
    private readonly IAuditTrailManager _auditTrailManager;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public RateCardAuditTrailHandler(IAuditTrailManager auditTrailManager, IHttpContextAccessor httpContextAccessor)
    {
        _auditTrailManager = auditTrailManager;
        _httpContextAccessor = httpContextAccessor;
    }

    public override Task CreatedAsync(CreatedContext<RateCard> context, CancellationToken cancellationToken = default)
        => RecordAsync(RatesAuditTrailEvents.RateCardCreated, context.Model);

    public override Task UpdatedAsync(UpdatedContext<RateCard> context, CancellationToken cancellationToken = default)
        => RecordAsync(RatesAuditTrailEvents.RateCardUpdated, context.Model);

    public override Task DeletedAsync(DeletedContext<RateCard> context, CancellationToken cancellationToken = default)
        => RecordAsync(RatesAuditTrailEvents.RateCardDeleted, context.Model);

    private Task RecordAsync(string name, RateCard card)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        return _auditTrailManager.RecordEventAsync(new AuditTrailContext<RateCardAuditData>(
            name,
            RatesAuditTrailEvents.CategoryName,
            card.ItemId,
            userId: user?.FindFirstValue(ClaimTypes.NameIdentifier),
            userName: user?.Identity?.Name,
            new RateCardAuditData
            {
                Name = card.Name,
                Scope = $"{card.ScopeKind} {card.Scope}".Trim(),
                Currency = card.Currency,
                Status = card.Status.ToString(),
                EffectiveFrom = card.EffectiveFrom,
                EffectiveTo = card.EffectiveTo,
                DefaultRate = card.DefaultRate,
                Lines = card.Lines.Select(line => new RateLine
                {
                    WorkRoleId = line.WorkRoleId,
                    TimeStageId = line.TimeStageId,
                    Kind = line.Kind,
                    Value = line.Value,
                }).ToList(),
            }));
    }
}
