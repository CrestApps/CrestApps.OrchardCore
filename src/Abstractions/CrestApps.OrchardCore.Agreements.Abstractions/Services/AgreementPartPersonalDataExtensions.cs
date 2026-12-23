using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers what knows the personal data in the terms modules keep on agreements.
/// </summary>
public static class AgreementPartPersonalDataExtensions
{
    /// <summary>
    /// Adds what knows the personal data in one part of agreements.
    /// </summary>
    /// <typeparam name="TPart">The type that knows it.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddAgreementPartPersonalData<TPart>(this IServiceCollection services)
        where TPart : class, IAgreementPartPersonalData
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgreementPartPersonalData, TPart>());

        return services;
    }
}
