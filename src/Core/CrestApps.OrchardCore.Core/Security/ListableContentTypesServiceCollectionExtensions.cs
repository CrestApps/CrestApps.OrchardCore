using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore;

/// <summary>
/// Registers the handlers that let people search records by the content types they may list.
/// </summary>
public static class ListableContentTypesServiceCollectionExtensions
{
    /// <summary>
    /// Adds a <see cref="ListableContentTypesAuthorizationHandler"/> with the <see cref="Lazy{T}"/> of
    /// <see cref="IAuthorizationService"/> it takes. Every permission check builds all handlers, so a handler that is added
    /// without it stops them all.
    /// </summary>
    /// <typeparam name="THandler">The handler.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddListableContentTypesAuthorizationHandler<THandler>(this IServiceCollection services)
        where THandler : ListableContentTypesAuthorizationHandler
    {
        services.TryAddScoped(sp => new Lazy<IAuthorizationService>(sp.GetRequiredService<IAuthorizationService>));

        return services.AddScoped<IAuthorizationHandler, THandler>();
    }
}
