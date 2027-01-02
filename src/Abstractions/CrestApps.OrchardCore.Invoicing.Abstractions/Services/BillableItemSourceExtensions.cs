using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// Registration of billable item sources.
/// </summary>
public static class BillableItemSourceExtensions
{
    /// <summary>
    /// Adds a kind of billable item a module makes, so billing review names it and posting rules can trust it.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="sourceType">The <see cref="Models.BillableItem.SourceType"/> of its items.</param>
    /// <param name="displayName">The name people see.</param>
    /// <param name="description">What a posting rule of the source approves, or <see langword="null"/>.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddBillableItemSource(this IServiceCollection services, string sourceType, LocalizationSource displayName, LocalizationSource description = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(sourceType);
        ArgumentNullException.ThrowIfNull(displayName);

        services.Configure<BillableItemSourceOptions>(options => options.Sources[sourceType] = new BillableItemSource(displayName, description));

        return services;
    }
}
