using CrestApps.OrchardCore.Workforce.ContactCenter.Models;
using CrestApps.OrchardCore.Workforce.Core.Services;
using static CrestApps.OrchardCore.Workforce.Core.Services.WorkforceSetting;

namespace CrestApps.OrchardCore.Workforce.ContactCenter;

internal sealed class PlanningSettingUsage : IWorkforceSettingUsage
{
    public async Task<bool> IsUsedAsync(IServiceProvider services, string kind, string id, CancellationToken token)
        => kind == "activityCode"
            ? await AnyAsync<AdherenceRuleSet>(services, set => set.Rules.Any(rule => rule.ActivityCodeId == id), token)
            : kind == "planningGroup" && (
            await AnyAsync<Forecast>(services, f => f.PlanningGroupId == id, token) ||
            await AnyAsync<ForecastEvent>(services, e => e.PlanningGroupIds.Contains(id), token) ||
            await AnyAsync<CapacityPlan>(services, p => p.PlanningGroupId == id, token) ||
            await AnyAsync<IntradayOffer>(services, o => o.PlanningGroupId == id, token));
}
