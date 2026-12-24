using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.AccessChanges;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using Microsoft.Extensions.Localization;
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
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolsAuditTrailEventDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolsAuditTrailEventDisplayDriver(IStringLocalizer<AIToolsAuditTrailEventDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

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
                Initialize<AIToolAccessChangeEventViewModel>("AIToolAccessChangeEventData_SummaryAdmin", model => Populate(model, change))
                    .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "EventData:10"),
                Initialize<AIToolAccessChangeEventViewModel>("AIToolAccessChangeEventDetail_DetailAdmin", model => Populate(model, change))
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

    private void Populate(AIToolAccessChangeEventViewModel model, AIToolAccessChangeData change)
    {
        model.Data = change;
        model.ResourceType = GetResourceTypeName(change.ResourceType);
    }

    // What was recorded is a fixed name, for programs; another module may record its own.
    private string GetResourceTypeName(string resourceType)
        => resourceType switch
        {
            AIToolAccessChangeTypes.McpToolPin => S["Remote MCP tool"],
            nameof(AIToolAccessResourceType.ToolInstance) => S["Tool instance"],
            nameof(AIToolAccessResourceType.McpConnection) => S["MCP connection"],
            nameof(AIToolAccessResourceType.A2AConnection) => S["A2A connection"],
            nameof(AIToolAccessResourceType.AgentProfile) => S["Agent"],
            nameof(AIToolAccessResourceType.McpPrompt) => S["MCP prompt"],
            nameof(AIToolAccessResourceType.McpResource) => S["MCP resource"],
            AIToolAccessSettingsChanges.SettingsResourceType => S["Settings"],
            AIWorkflowTaskAccessChanges.ResourceType => S["Workflow task"],
            AIApiKeyAccessSettings.ResourceType => S["API key"],
            _ => resourceType,
        };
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

    /// <summary>
    /// Gets or sets the name of the type of record that changed, for the reader.
    /// </summary>
    public string ResourceType { get; set; }
}
