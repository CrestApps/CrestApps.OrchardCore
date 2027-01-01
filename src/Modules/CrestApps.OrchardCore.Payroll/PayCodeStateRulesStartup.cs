using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Drivers;
using CrestApps.OrchardCore.Payroll.Migrations;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Navigation;
using CrestApps.OrchardCore.Payroll.Recipes;
using CrestApps.OrchardCore.Payroll.Services;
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

namespace CrestApps.OrchardCore.Payroll;

/// <summary>
/// The pay a state counts differently: the table, the records of the United States, and the page.
/// </summary>
[Feature(PayrollConstants.Features.Payroll)]
public sealed class PayCodeStateRulesStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<CatalogRecipeSeeder>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<PayCodeStateRule>, PayCodeStateRuleHandler>());
        services.AddDataMigration<PayCodeStateRuleMigrations>()
            .AddIndexProvider<PayCodeStateRuleIndexProvider>();
        services.AddDisplayDriver<PayCodeStateRule, PayCodeStateRuleDisplayDriver>();
        services.AddShippedTaxRecords<PayCodeStateRule, IPayCodeStateRuleManager>(new ShippedTaxRecordsOptions<PayCodeStateRule>
        {
            Id = "state-pay-rules-us",
            Name = LocalizationSource.Create<PayCodeStateRulesStartup>("State pay rules (United States)"),
            Permission = PayrollPermissions.ManagePaySetup,
            ModuleId = typeof(PayCodeStateRulesStartup).Assembly.GetName().Name,
            RecipeFileNames = [PayCodeStateRuleMigrations.RecipeFileName],
            StepName = PayrollConstants.PayCodeStateRulesRecipeStepName,
            EntriesName = PayCodeStateRulesRecipeStep.EntriesName,
            NameOf = (_, rule) => $"{rule.Jurisdiction}: {string.Join(", ", rule.FormBoxes ?? [])}",
        });
        services.AddNavigationProvider<PayCodeStateRulesAdminMenu>();
    }
}
