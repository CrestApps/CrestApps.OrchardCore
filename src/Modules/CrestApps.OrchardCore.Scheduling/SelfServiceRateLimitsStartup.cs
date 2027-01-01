using CrestApps.OrchardCore.Core.Throttling;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Scheduling;

/// <summary>
/// With Orchard Core's Rate Limits feature on, holds each network to a number of booking posts in a window, across every
/// booking page, and to a number of posts that confirm, move or cancel a booking. A private or loopback address gets higher
/// numbers, since behind a proxy whose forwarded address no one applied it is every visitor's. The limits show read-only
/// under Tools › Rate Limits, where a Group policy on <c>scheduling-booking</c> or <c>scheduling-booking-manage</c> can add
/// stricter limits.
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

    /// <summary>
    /// How many posts that confirm, move or cancel a booking one network may make in ten minutes. They need the secret link of
    /// a booking, so the number is higher than that of booking posts.
    /// </summary>
    internal const int ChangesPerWindow = 60;

    /// <summary>
    /// How many of those posts one private or loopback address may make in ten minutes, in the same proportion.
    /// </summary>
    internal const int ChangesPerSharedNetworkPerWindow =
        ChangesPerWindow * (SelfServiceStartup.BookingsPerSharedNetwork / SelfServiceStartup.BookingsPerNetwork);

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<RateLimitsOptions>(options => options
            .AddNetworkGroupRateLimit(SchedulingConstants.RateLimitGroups.Booking, BookingsPerWindow, BookingsPerSharedNetworkPerWindow, TimeSpan.FromMinutes(10))
            .AddNetworkGroupRateLimit(SchedulingConstants.RateLimitGroups.ManageBooking, ChangesPerWindow, ChangesPerSharedNetworkPerWindow, TimeSpan.FromMinutes(10)));
    }
}
