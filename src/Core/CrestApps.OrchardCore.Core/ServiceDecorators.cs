using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Core;

/// <summary>
/// Wraps services other features registered, keyed ones included, keeping each one's lifetime.
/// </summary>
public static class ServiceDecorators
{
    /// <summary>
    /// The order of the startups that decorate: after every startup that registers what they wrap.
    /// </summary>
    public const int Order = 10_000;

    /// <summary>
    /// Wraps every registration of a service, keeping its lifetime and key.
    /// </summary>
    /// <typeparam name="TService">The service.</typeparam>
    /// <param name="services">The services.</param>
    /// <param name="decorate">Wraps the service that was registered.</param>
    public static void Decorate<TService>(IServiceCollection services, Func<IServiceProvider, TService, TService> decorate)
        where TService : class
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(decorate);

        foreach (var descriptor in services.Where(descriptor => descriptor.ServiceType == typeof(TService)).ToList())
        {
            var index = services.IndexOf(descriptor);

            services[index] = descriptor.IsKeyedService
                ? new ServiceDescriptor(typeof(TService), descriptor.ServiceKey, (serviceProvider, key) => decorate(serviceProvider, (TService)CreateKeyed(serviceProvider, descriptor, key)), descriptor.Lifetime)
                : new ServiceDescriptor(typeof(TService), serviceProvider => decorate(serviceProvider, (TService)Create(serviceProvider, descriptor)), descriptor.Lifetime);
        }
    }

    private static object Create(IServiceProvider serviceProvider, ServiceDescriptor descriptor)
        => descriptor.ImplementationInstance
            ?? descriptor.ImplementationFactory?.Invoke(serviceProvider)
            ?? ActivatorUtilities.CreateInstance(serviceProvider, descriptor.ImplementationType);

    private static object CreateKeyed(IServiceProvider serviceProvider, ServiceDescriptor descriptor, object key)
        => descriptor.KeyedImplementationInstance
            ?? descriptor.KeyedImplementationFactory?.Invoke(serviceProvider, key)
            ?? ActivatorUtilities.CreateInstance(serviceProvider, descriptor.KeyedImplementationType);
}
