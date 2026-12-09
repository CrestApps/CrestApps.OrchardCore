using CrestApps.Core.AI;
using CrestApps.OrchardCore.Workforce.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Workforce;

[Feature(WorkforceConstants.Features.Portal)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class PortalToolsStartup(IStringLocalizer<PortalToolsStartup> S) : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListMyWorkNotificationsTool>(ListMyWorkNotificationsTool.ToolName)
            .WithTitle(S["List My Work Notifications"])
            .WithDescription(S["Lists your work inbox and notification choices."])
            .WithCategory(S["Workforce"])
            .Selectable();

        services.AddCoreAITool<SaveMyWorkNotificationSettingsTool>(SaveMyWorkNotificationSettingsTool.ToolName)
            .WithTitle(S["Save My Work Notification Settings"])
            .WithDescription(S["Changes your work notifications. Each supplied list replaces the enabled choices. Omit fields to keep them. Give both quiet times as HH:mm or both empty to clear."])
            .WithCategory(S["Workforce"])
            .Selectable().AsWrite();

        services.AddCoreAITool<RenewMyScheduleFeedAddressTool>(RenewMyScheduleFeedAddressTool.ToolName)
            .WithTitle(S["Renew My Schedule Feed Address"])
            .WithDescription(S["Invalidates your old schedule subscription. Open My Work settings to copy the replacement privately."])
            .WithCategory(S["Workforce"])
            .Selectable().AsWrite().RequireApproval();

        services.AddCoreAITool<ListMyTeamApprovalsTool>(ListMyTeamApprovalsTool.ToolName)
            .WithTitle(S["List My Team Approvals"])
            .WithDescription(S["Lists up to 50 pending items per approval queue for teams you manage."])
            .WithCategory(S["Workforce"])
            .Selectable();
    }
}
