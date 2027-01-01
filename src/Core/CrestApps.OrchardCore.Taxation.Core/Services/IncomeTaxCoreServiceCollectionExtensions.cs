using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Localization;
using OrchardCore.Modules;
using YesSql.Indexes;
using YesSql.Sql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// Registers income tax rules and the built-in income tax provider.
/// </summary>
public static class IncomeTaxCoreServiceCollectionExtensions
{
    /// <summary>
    /// Registers the rules, the built-in provider, the tax categories every country has and the election fields of any
    /// jurisdiction, on top of Taxation's tables. Calling it twice adds nothing twice.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddIncomeTaxCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (services.Any(descriptor => descriptor.ServiceType == typeof(IncomeTaxMarker)))
        {
            return services;
        }

        services.AddSingleton<IncomeTaxMarker>();
        services.AddTaxTablesCore();
        services.TryAddScoped<IncomeTaxRuleStore>();
        services.TryAddScoped<IIncomeTaxRuleManager, IncomeTaxRuleManager>();
        services.TryAddScoped<IncomeTaxReciprocityStore>();
        services.TryAddScoped<IIncomeTaxReciprocityManager, IncomeTaxReciprocityManager>();
        services.TryAddScoped<ICatalogManager<IncomeTaxReciprocity>>(serviceProvider => serviceProvider.GetRequiredService<IIncomeTaxReciprocityManager>());
        services.TryAddScoped<IncomeTaxCertificateStore>();
        services.TryAddScoped<IIncomeTaxCertificateManager, IncomeTaxCertificateManager>();
        services.TryAddScoped<ICatalogManager<IncomeTaxCertificate>>(serviceProvider => serviceProvider.GetRequiredService<IIncomeTaxCertificateManager>());
        services.TryAddScoped<IncomeTaxCoverageStore>();
        services.TryAddScoped<IIncomeTaxCoverageManager, IncomeTaxCoverageManager>();
        services.TryAddScoped<ICatalogManager<IncomeTaxCoverage>>(serviceProvider => serviceProvider.GetRequiredService<IIncomeTaxCoverageManager>());
        services.TryAddScoped<ICatalogManager<IncomeTaxRule>>(serviceProvider => serviceProvider.GetRequiredService<IIncomeTaxRuleManager>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IIncomeTaxProvider, IncomeTaxRulesProvider>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITaxTableUsage, IncomeTaxRuleTableUsage>());
        services.TryAddScoped<IIncomeTaxRulesEndingService, IncomeTaxRulesEndingService>();

        // Any jurisdiction gets the usual withholding fields until a country pack gives its own form.
        services.AddElectionFieldSet(GenericElectionFields.Create());

        // The tax categories every country has; a country pack adds its own.
        services.AddIncomeTaxCategory(IncomeTaxCategories.IncomeTax, LocalizationSource.Create("Income tax", typeof(IncomeTaxCoreServiceCollectionExtensions)));
        services.AddIncomeTaxCategory(IncomeTaxCategories.SocialInsurance, LocalizationSource.Create("Social insurance (pensionable earnings)", typeof(IncomeTaxCoreServiceCollectionExtensions)));
        services.AddIncomeTaxCategory(IncomeTaxCategories.Unemployment, LocalizationSource.Create("Unemployment insurance (insurable earnings)", typeof(IncomeTaxCoreServiceCollectionExtensions)));

        return services;
    }

    private sealed class IncomeTaxMarker;
}
