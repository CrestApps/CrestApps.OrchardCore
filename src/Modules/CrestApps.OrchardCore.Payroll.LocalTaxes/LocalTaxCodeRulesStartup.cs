using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Drivers;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Indexes;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Migrations;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Models;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Navigation;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Recipes;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Services;
using CrestApps.OrchardCore.Taxation.Core;
using CrestApps.OrchardCore.Taxation.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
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
        services.AddShippedTaxRecords<LocalTaxCodeRule, ILocalTaxCodeRuleManager>(new ShippedTaxRecordsOptions<LocalTaxCodeRule>
        {
            Id = "local-tax-codes-us",
            Name = LocalizationSource.Create<LocalTaxCodeRulesStartup>("Local tax codes (United States)"),
            Permission = PayrollPermissions.ManagePaySetup,
            ModuleId = typeof(LocalTaxCodeRulesStartup).Assembly.GetName().Name,
            RecipeFileNames = [LocalTaxCodeRuleMigrations.RecipeFileName],
            StepName = LocalTaxesConstants.CodeRulesRecipeStepName,
            EntriesName = LocalTaxCodeRulesRecipeStep.EntriesName,
            NameOf = (_, rule) => rule.Jurisdiction,
        });
    }
}
