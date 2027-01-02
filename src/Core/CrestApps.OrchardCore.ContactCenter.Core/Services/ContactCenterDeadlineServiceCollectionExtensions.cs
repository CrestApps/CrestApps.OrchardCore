using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.ContactCenter.Core.Services;

/// <summary>
/// Registers the scheduler of work that is due at a moment.
/// </summary>
public static class ContactCenterDeadlineServiceCollectionExtensions
{
    /// <summary>
    /// Adds the deadline scheduler once, however many features ask for it, with the time its timers run in.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddContactCenterDeadlines(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IContactCenterDeadlineScheduler, ContactCenterDeadlineScheduler>();

        return services;
    }
}
