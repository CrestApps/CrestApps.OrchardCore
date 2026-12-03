using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Throttling;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Scheduling;

/// <summary>
/// Registers what the public booking pages need: the per-network attempt policy that throttles booking whether or not
/// Orchard Core's Rate Limits feature is on, and the signed tokens of e-mail confirmation links.
/// </summary>
[Feature(SchedulingConstants.Features.SelfService)]
public sealed class SelfServiceStartup : StartupBase
{
    /// <summary>
    /// How many bookings one network may make from the public booking pages in <see cref="BookingWindow"/>.
    /// </summary>
    internal const int BookingsPerNetwork = 10;

    internal static readonly TimeSpan BookingWindow = TimeSpan.FromHours(1);

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddSignedLinks();
        services.AddAttemptPolicy(SchedulingConstants.AttemptPolicies.BookingNetwork, BookingsPerNetwork, BookingWindow);
    }
}
