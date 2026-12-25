using CrestApps.OrchardCore.Core.Handlers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.ContentManagement.Handlers;

namespace CrestApps.OrchardCore;

/// <summary>
/// Registers the content handlers that hold a part's value to the people who may choose it.
/// </summary>
public static class ProtectedPartServiceCollectionExtensions
{
    /// <summary>
    /// Adds a <see cref="ProtectedPartHandlerBase{TPart, TValue}"/> as a content handler, with the
    /// <see cref="Lazy{T}"/> of <see cref="IAuthorizationService"/> it takes.
    /// </summary>
    /// <typeparam name="THandler">The handler.</typeparam>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddProtectedPartHandler<THandler>(this IServiceCollection services)
        where THandler : class, IContentHandler
    {
        services.TryAddScoped(sp => new Lazy<IAuthorizationService>(sp.GetRequiredService<IAuthorizationService>));

        return services.AddScoped<IContentHandler, THandler>();
    }
}
