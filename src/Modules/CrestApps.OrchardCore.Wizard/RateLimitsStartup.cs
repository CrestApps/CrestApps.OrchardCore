using CrestApps.OrchardCore.Core.Throttling;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Wizard;

/// <summary>
/// Holds each visitor to <see cref="RequestsPerMinute"/> wizard requests a minute when Orchard Core's Rate Limits
/// feature is enabled. The wizard routes are public, and the first submission of a wizard stores a session.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class RateLimitsStartup : StartupBase
{
    /// <summary>
    /// The wizard requests a visitor may make in a minute.
    /// </summary>
    public const int RequestsPerMinute = 60;

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<RateLimitsOptions>(options => options.AddClientGroupRateLimit(
            WizardConstants.RateLimitGroups.Wizard,
            RequestsPerMinute,
            TimeSpan.FromMinutes(1)));
    }
}
