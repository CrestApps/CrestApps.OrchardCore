using System.Security.Claims;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Rates.Models;
using Microsoft.AspNetCore.Http;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.Rates.AuditTrail;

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
