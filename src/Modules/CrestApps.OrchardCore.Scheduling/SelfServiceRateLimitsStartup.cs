using CrestApps.OrchardCore.Core.Throttling;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Scheduling;

/// <summary>
/// With Orchard Core's Rate Limits feature on, holds each network to a number of booking posts in a window, across every
/// booking page. A private or loopback address gets a higher number, since behind a proxy whose forwarded address no one
/// applied it is every visitor's. It shows read-only under Tools › Rate Limits, where a Group policy on
/// <c>scheduling-booking</c> can add stricter limits.
/// </summary>
[Feature(SchedulingConstants.Features.SelfService)]
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class SelfServiceRateLimitsStartup : StartupBase
{
    /// <summary>
    /// How many booking posts one network may make in ten minutes.
    /// </summary>
    internal const int BookingsPerWindow = 20;

    /// <summary>
    /// How many booking posts one private or loopback address may make in ten minutes: as many times
    /// <see cref="BookingsPerWindow"/> as the attempt policies allow it bookings.
    /// </summary>
    internal const int BookingsPerSharedNetworkPerWindow =
        BookingsPerWindow * (SelfServiceStartup.BookingsPerSharedNetwork / SelfServiceStartup.BookingsPerNetwork);

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<RateLimitsOptions>(options => options.AddNetworkGroupRateLimit(
            SchedulingConstants.RateLimitGroups.Booking,
            BookingsPerWindow,
            BookingsPerSharedNetworkPerWindow,
            TimeSpan.FromMinutes(10)));
    }
}
