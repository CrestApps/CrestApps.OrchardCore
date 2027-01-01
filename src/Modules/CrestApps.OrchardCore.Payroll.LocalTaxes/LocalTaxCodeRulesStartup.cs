using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Indexes;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Services;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Drivers;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Migrations;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Models;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Navigation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes;

/// <summary>
/// How each state's local tax codes are found: their table, the rules of the United States, and their page.
/// </summary>
[Feature(LocalTaxesConstants.Feature)]
public sealed class LocalTaxCodeRulesStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<LocalTaxCodeRuleStore>();
        services.TryAddScoped<ILocalTaxCodeRuleManager, LocalTaxCodeRuleManager>();
        services.TryAddScoped<ICatalogManager<LocalTaxCodeRule>>(serviceProvider => serviceProvider.GetRequiredService<ILocalTaxCodeRuleManager>());
        services.TryAddScoped<CatalogRecipeSeeder>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<LocalTaxCodeRule>, LocalTaxCodeRuleHandler>());
        services.AddDataMigration<LocalTaxCodeRuleMigrations>()
            .AddIndexProvider<LocalTaxCodeRuleIndexProvider>();
        services.AddDisplayDriver<LocalTaxCodeRule, LocalTaxCodeRuleDisplayDriver>();
        services.AddNavigationProvider<LocalTaxCodeRulesAdminMenu>();
    }
}
