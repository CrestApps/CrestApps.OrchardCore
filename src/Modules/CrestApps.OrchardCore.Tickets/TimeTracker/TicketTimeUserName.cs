using System.Security.Claims;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tickets.TimeTracker;

/// <summary>
/// The name a person's time on a ticket shows, as their own clocking in gives it.
/// </summary>
internal static class TicketTimeUserName
{
    /// <summary>
    /// Gets the name.
    /// </summary>
    /// <param name="services">The services of the request.</param>
    /// <param name="user">The person.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Their display name, or their user name.</returns>
    public static async Task<string> GetAsync(IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var name = user.Identity?.Name;

        return services.GetService<IDisplayNameProvider>() is { } names
            && services.GetService<UserManager<IUser>>() is { } users
            && await users.GetUserAsync(user) is { } found
            ? await names.GetAsync(found, cancellationToken) ?? name
            : name;
    }
}
