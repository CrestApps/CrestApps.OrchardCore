using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Tickets.AI;
using CrestApps.OrchardCore.Tickets.AI.Access;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets;

/// <summary>
/// The AI tools that read and decide the approval of a ticket, while tickets can wait for one.
/// </summary>
[Feature(TicketsConstants.Features.Approvals)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIApprovalToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIApprovalToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIApprovalToolsStartup(IStringLocalizer<AIApprovalToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<GetTicketApprovalTool>(GetTicketApprovalTool.TheName)
            .WithTitle(S["Get ticket approval"])
            .WithDescription(S["Reads what a ticket asks approval for and the decisions so far, for an approver or someone who may view the ticket."])
            .WithCategory(S["Tickets"])
            .AsRead()
            .RequirePolicy<TicketApprovalPolicy>()
            .Selectable();

        services.AddCoreAITool<DecideTicketApprovalTool>(DecideTicketApprovalTool.TheName)
            .WithTitle(S["Decide ticket approval"])
            .WithDescription(S["Approves or refuses the step a ticket waits for, as its approver. The requester is told, and a decision can't be undone."])
            .WithCategory(S["Tickets"])
            .AsDestructive()
            .RequirePolicy<TicketApprovalPolicy>()
            .Selectable();

        services.AddAIToolCallDescriber<TicketCallDescriber>(DecideTicketApprovalTool.TheName);
    }
}
