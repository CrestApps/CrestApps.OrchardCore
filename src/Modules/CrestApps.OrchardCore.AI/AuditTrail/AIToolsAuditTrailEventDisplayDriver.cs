using OrchardCore;
using OrchardCore.AuditTrail.Models;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Entities;

namespace CrestApps.OrchardCore.AI.AuditTrail;

/// <summary>
/// Shows what an event of the "AI tools" category recorded: for a tool call, the tool, the outcome and why, who called
/// it and how, and who let it run; for an access change, what changed, from what to what, and whether it lets in more.
/// </summary>
public sealed class AIToolsAuditTrailEventDisplayDriver : DisplayDriver<AuditTrailEvent>
{
    /// <inheritdoc/>
    public override IDisplayResult Display(AuditTrailEvent auditTrailEvent, BuildDisplayContext context)
    {
        if (auditTrailEvent.Category != AIToolsAuditTrailEvents.CategoryName)
        {
            return null;
        }

        if (auditTrailEvent.TryGet<AIToolAccessChangeData>(out var change))
        {
            return Combine(
                Initialize<AIToolAccessChangeEventViewModel>("AIToolAccessChangeEventData_SummaryAdmin", model => model.Data = change)
                    .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "EventData:10"),
                Initialize<AIToolAccessChangeEventViewModel>("AIToolAccessChangeEventDetail_DetailAdmin", model => model.Data = change)
                    .Location(OrchardCoreConstants.DisplayType.DetailAdmin, "Content:10"));
        }

        if (auditTrailEvent.TryGet<AIToolAuditData>(out var call))
        {
            return Combine(
                Initialize<AIToolAuditEventViewModel>("AIToolAuditEventData_SummaryAdmin", model => model.Data = call)
                    .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "EventData:10"),
                Initialize<AIToolAuditEventViewModel>("AIToolAuditEventDetail_DetailAdmin", model => model.Data = call)
                    .Location(OrchardCoreConstants.DisplayType.DetailAdmin, "Content:10"));
        }

        return null;
    }
}

/// <summary>
/// The view model of an AI tool call recorded in the Audit Trail.
/// </summary>
public class AIToolAuditEventViewModel
{
    /// <summary>
    /// Gets or sets what was recorded.
    /// </summary>
    public AIToolAuditData Data { get; set; }
}

/// <summary>
/// The view model of a change to who may use an AI tool, recorded in the Audit Trail.
/// </summary>
public class AIToolAccessChangeEventViewModel
{
    /// <summary>
    /// Gets or sets what was recorded.
    /// </summary>
    public AIToolAccessChangeData Data { get; set; }
}
