using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Learning.Moodle;

/// <summary>
/// Holds each visitor to a number of old addresses a minute, when Orchard Core Rate Limits is on. The numbers in them are
/// easy to count through, and each is looked up.
/// </summary>
[Feature(MoodleConstants.AddressesFeature)]
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class AddressesRateLimitsStartup : StartupBase
{
    /// <summary>
    /// How many addresses a visitor may open a minute. A class may share one address on the internet.
    /// </summary>
    public const int RequestsPerMinute = 240;

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<RateLimitsOptions>(options => options.AddGroupRateLimit(
            MoodleConstants.AddressesRateLimitGroup,
            RateLimitPartitionHelpers.CreateFixedWindowPerIpPolicy(
                policyName: MoodleConstants.AddressesRateLimitGroup,
                permitLimit: RequestsPerMinute,
                window: TimeSpan.FromMinutes(1))));
}
