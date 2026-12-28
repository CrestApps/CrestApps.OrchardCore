using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.ContactCenter.AI;
using CrestApps.OrchardCore.ContactCenter.AI.Access;
using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Reports.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContactCenter;

/// <summary>
/// Adds the Contact Center AI tools: read-only tools an AI profile can use so a manager can ask why an agent is not getting
/// calls, what is in a queue or campaign and why work is not being dialed. Every tool needs the supervisor permission,
/// which an administrator holds through the manage permission it is implied by. A tool about one agent or activity has a
/// policy that also checks the caller oversees it, and the configuration tool one that checks the permission of the admin
/// page behind each setting. The others list, and leave out what the caller does not oversee.
/// </summary>
[Feature(ContactCenterConstants.Feature.AITools)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class ContactCenterAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContactCenterAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ContactCenterAIToolsStartup(IStringLocalizer<ContactCenterAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        // The readers the supervisor dashboard and the reports use, so the tools and the screens never disagree. They are
        // registered here too because the tools do not need the Reports feature to be on.
        services.TryAddScoped<AgentAvailabilityReader>();
        services.TryAddScoped<DialerRecordClassifier>();
        services.TryAddScoped<IDialerQueueInventoryService, DialerQueueInventoryService>();

        services.AddCoreAITool<ExplainAgentNoCallsTool>(ExplainAgentNoCallsTool.ToolName)
            .WithTitle(S["Explain why an agent gets no calls"])
            .WithDescription(S["Explains why an agent is not receiving calls or preview offers: sign-in, presence, session, capacity, held work, queue state and recent offers and decisions."])
            .WithCategory(S["Contact center"])
            .AsRead()
            .RequirePolicy<ExplainAgentPolicy>()
            .Selectable();

        services.AddCoreAITool<QueueInventoryTool>(QueueInventoryTool.ToolName)
            .WithTitle(S["Queue and campaign inventory"])
            .WithDescription(S["Shows what each campaign and queue holds: waiting, reserved, assigned, dialable now, held back and why, records in no queue and records assigned for manual work."])
            .WithCategory(S["Contact center"])
            .AsRead()
            .RequirePermission(ContactCenterPermissions.MonitorContactCenter)
            .Selectable();

        services.AddCoreAITool<DispatchDiagnosticsTool>(DispatchDiagnosticsTool.ToolName)
            .WithTitle(S["Dispatch diagnostics"])
            .WithDescription(S["Says whether routing and the dialer are working for each queue and campaign, and which queues have work due but nothing happening."])
            .WithCategory(S["Contact center"])
            .AsRead()
            .RequirePermission(ContactCenterPermissions.MonitorContactCenter)
            .Selectable();

        services.AddCoreAITool<DecisionLogTool>(DecisionLogTool.ToolName)
            .WithTitle(S["Dialer decision log"])
            .WithDescription(S["Queries routing decisions and dial suppressions by agent, campaign, queue, activity, reason and time, and calls out a queue drained in seconds."])
            .WithCategory(S["Contact center"])
            .AsRead()
            .RequirePermission(ContactCenterPermissions.MonitorContactCenter)
            .Selectable();

        services.AddCoreAITool<ExplainActivityTool>(ExplainActivityTool.ToolName)
            .WithTitle(S["Explain an activity"])
            .WithDescription(S["Explains one activity: its status, owner, queue item, dialer profile, destination and why it is or is not dialable. It can send the contact's number to the national do-not-call registries the site checks, as the dialer does."])
            .WithCategory(S["Contact center"])

            // The dialer's compliance gate asks the do-not-call registries over the internet, which can be billed.
            .AsExternal()
            .RequirePolicy<ExplainActivityPolicy>()
            .Selectable();

        services.AddCoreAITool<ListConfigurationTool>(ListConfigurationTool.ToolName)
            .WithTitle(S["Campaigns, profiles and queues"])
            .WithDescription(S["Lists the campaigns and queues a supervisor oversees. Queue settings also need the permission to manage queues, and dialer profiles the permission to manage the dialer."])
            .WithCategory(S["Contact center"])
            .AsRead()
            .RequirePolicy<ListConfigurationPolicy>()
            .Selectable();

        services.AddCoreAITool<AgentRosterTool>(AgentRosterTool.ToolName)
            .WithTitle(S["Agent roster"])
            .WithDescription(S["Lists who is signed in where, with status, capacity and current work."])
            .WithCategory(S["Contact center"])
            .AsRead()
            .RequirePermission(ContactCenterPermissions.MonitorContactCenter)
            .Selectable();

        services.AddCoreAITool<StuckWorkTool>(StuckWorkTool.ToolName)
            .WithTitle(S["Stuck work"])
            .WithDescription(S["Finds reservations nobody released, stranded activities, stalled queues and agents with a stale state."])
            .WithCategory(S["Contact center"])
            .AsRead()
            .RequirePermission(ContactCenterPermissions.MonitorContactCenter)
            .Selectable();
    }
}
