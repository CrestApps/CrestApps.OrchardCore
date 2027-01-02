using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Email;

namespace CrestApps.OrchardCore.Core.Emails;

/// <summary>
/// Keeps emails back while quiet work runs.
/// </summary>
public static class QuietEmailServiceCollectionExtensions
{
    /// <summary>
    /// Sends no email while <see cref="QuietWork"/> is active. Call it in a startup with the order
    /// <see cref="ServiceDecorators.Order"/>, as it decorates the email service of the site.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The same services.</returns>
    public static IServiceCollection AddQuietEmails(this IServiceCollection services)
    {
        ServiceDecorators.Decorate<IEmailService>(services, (serviceProvider, inner) => ActivatorUtilities.CreateInstance<QuietEmailService>(serviceProvider, inner));

        return services;
    }
}
