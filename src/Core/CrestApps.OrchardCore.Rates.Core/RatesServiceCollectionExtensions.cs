using CrestApps.Core.Handlers;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Rates.Core.Services;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Localization;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the core services of Rates.
/// </summary>
public static class RatesCoreServiceCollectionExtensions
{
    /// <summary>
    /// Adds the stores and managers of work roles and rate cards. The feature that imports them registers their rules
    /// (<c>WorkRoleHandler</c>, <c>RateCardHandler</c>), so a recipe and the editor check the same set.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddRatesCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<WorkRoleStore>();
        services.TryAddScoped<ICatalog<WorkRole>>(provider => provider.GetRequiredService<WorkRoleStore>());
        services.TryAddScoped<WorkRoleManager>();
        services.TryAddScoped<IWorkRoleManager>(provider => provider.GetRequiredService<WorkRoleManager>());
        services.TryAddScoped<ICatalogManager<WorkRole>>(provider => provider.GetRequiredService<WorkRoleManager>());

        services.TryAddScoped<RateCardStore>();
        services.TryAddScoped<ICatalog<RateCard>>(provider => provider.GetRequiredService<RateCardStore>());
        services.TryAddScoped<RateCardManager>();
        services.TryAddScoped<IRateCardManager>(provider => provider.GetRequiredService<RateCardManager>());
        services.TryAddScoped<ICatalogManager<RateCard>>(provider => provider.GetRequiredService<RateCardManager>());
        services.AddRateUsage<RateCardWorkRoleUsage>();
        services.TryAddScoped<IRateResolver, RateResolver>();

        // The party scope is built in: every card for an account has it, whatever provider names the accounts.
        services.Configure<RateScopeOptions>(options =>
        {
            options.Scopes.TryAdd(RatesConstants.ScopeKinds.Party, LocalizationSource.Create<RateCardHandler>("Account"));
            options.Orders.TryAdd(RatesConstants.ScopeKinds.Party, RateScopeOrders.Party);
        });

        return services;
    }
}
