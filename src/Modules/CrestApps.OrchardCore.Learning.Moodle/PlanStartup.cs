using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Plans;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Plans;
using CrestApps.OrchardCore.SiteLimits;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle;

/// <summary>
/// Compares a move with the plan of this site, on sites that can have one.
/// </summary>
[Feature(MoodleConstants.MoveFeature)]
[RequireFeatures(SiteLimitsConstants.Feature)]
public sealed class PlanStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IMoodlePlanCheck, MoodlePlanCheck>();
}
