using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http;
using OpenIddict.Core;
using OpenIddict.Server;
using OpenIddict.Validation;
using OrchardCore.Email;
using OrchardCore.Modules;
using OrchardCore.Notifications;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// Puts the clock and the recorder of a test in a tenant.
/// </summary>
internal static class SimulationServiceCollectionExtensions
{
    /// <summary>
    /// Makes a tenant's dates follow a clock. Sign-in cookies, OpenID tokens and protected data keep the system's time: their
    /// libraries read it themselves in places, and a token that is valid on one clock and not on the other helps no test.
    /// </summary>
    /// <param name="services">The tenant's services.</param>
    /// <param name="clock">The clock.</param>
    public static void AddSimulationClock(this IServiceCollection services, SimulationClock clock)
    {
        services.Replace(ServiceDescriptor.Singleton<IClock>(clock));
        services.Replace(ServiceDescriptor.Singleton(clock.TimeProvider));

        services.ConfigureAll<CookieAuthenticationOptions>(options => options.TimeProvider = TimeProvider.System);
        services.ConfigureAll<SecurityStampValidatorOptions>(options => options.TimeProvider = TimeProvider.System);
        services.ConfigureAll<OpenIddictCoreOptions>(options => options.TimeProvider = TimeProvider.System);
        services.ConfigureAll<OpenIddictServerOptions>(options => options.TimeProvider = TimeProvider.System);
        services.ConfigureAll<OpenIddictValidationOptions>(options => options.TimeProvider = TimeProvider.System);
    }

    /// <summary>
    /// Makes a tenant hand everything it sends outside to a recorder.
    /// </summary>
    /// <param name="services">The tenant's services.</param>
    /// <param name="recorder">The recorder.</param>
    public static void AddOutboundRecorder(this IServiceCollection services, OutboundRecorder recorder)
    {
        services.AddSingleton(recorder);
        services.Replace(ServiceDescriptor.Singleton<IEmailProviderResolver, RecordingEmailProvider>());
        services.Replace(ServiceDescriptor.Singleton<ISmsProviderResolver, RecordingSmsProviderResolver>());
        services.AddSingleton<INotificationEvents, RecordingNotificationEvents>();

        // It opens its own connection to a mail server, past every provider. Without it, such an address fails to send.
        foreach (var transport in services.Where(descriptor => !descriptor.IsKeyedService && descriptor.ImplementationType?.Name == "SmtpEmailTransport").ToList())
        {
            services.Remove(transport);
        }

        // First in the list is outermost, so its last step runs after every other filter's.
        services.Insert(0, ServiceDescriptor.Singleton<IHttpMessageHandlerBuilderFilter, RecordingHttpFilter>());
    }
}
