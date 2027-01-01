using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Throttling;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Scheduling;

/// <summary>
/// Registers what the public booking pages need: the attempt policies that throttle booking whether or not Orchard Core's
/// Rate Limits feature is on, and the signed tokens of e-mail confirmation links.
/// </summary>
[Feature(SchedulingConstants.Features.SelfService)]
public sealed class SelfServiceStartup : StartupBase
{
    /// <summary>
    /// How many bookings one network may make from the public booking pages in <see cref="BookingWindow"/>.
    /// </summary>
    internal const int BookingsPerNetwork = 10;

    /// <summary>
    /// How many bookings one private or loopback address, or none, may make in <see cref="BookingWindow"/>. Behind a proxy whose
    /// forwarded address no one applied that is every visitor of the site, so it is as high as the limit card payments share
    /// there (<c>payment-begin-proxy</c>), over the longer window bookings are counted in.
    /// </summary>
    internal const int BookingsPerSharedNetwork = 120;

    internal static readonly TimeSpan BookingWindow = TimeSpan.FromHours(1);

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddSignedLinks();
        AddBookingLimits(services);
    }

    /// <summary>
    /// Registers the attempt policies a customer's bookings count under, on the booking pages and through the AI tools, which
    /// work without these pages.
    /// </summary>
    /// <param name="services">The service collection.</param>
    internal static void AddBookingLimits(IServiceCollection services)
    {
        services.AddAttemptPolicy(SchedulingConstants.AttemptPolicies.BookingNetwork, BookingsPerNetwork, BookingWindow);
        services.AddSharedNetworkAttemptPolicy(SchedulingConstants.AttemptPolicies.BookingProxy, SchedulingConstants.AttemptPolicies.BookingNetwork, BookingsPerSharedNetwork, BookingWindow);
    }
}
