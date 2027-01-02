using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Approvals;

/// <summary>
/// The approver rule of Teams: the members of a team, with an optional minimum of them.
/// </summary>
[RequireFeatures(CrestApps.OrchardCore.Teams.TeamsConstants.Features.Teams)]
public sealed class TeamsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddApproverRuleProvider<Services.TeamApproverRuleProvider>();
    }
}
