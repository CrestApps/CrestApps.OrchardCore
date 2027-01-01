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
/// The days to report a new hire: the table, the records of the United States, and the page.
/// </summary>
[Feature(PayrollConstants.Features.Payroll)]
public sealed class NewHireReportingRulesStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<CatalogRecipeSeeder>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<NewHireReportingRule>, NewHireReportingRuleHandler>());
        services.AddDataMigration<NewHireReportingRuleMigrations>()
            .AddIndexProvider<NewHireReportingRuleIndexProvider>();
        services.AddDisplayDriver<NewHireReportingRule, NewHireReportingRuleDisplayDriver>();
        services.AddShippedTaxRecords<NewHireReportingRule, INewHireReportingRuleManager>(new ShippedTaxRecordsOptions<NewHireReportingRule>
        {
            Id = "new-hire-rules-us",
            Name = LocalizationSource.Create<NewHireReportingRulesStartup>("New hire rules (United States)"),
            Permission = PayrollPermissions.ManagePaySetup,
            ModuleId = typeof(NewHireReportingRulesStartup).Assembly.GetName().Name,
            RecipeFileNames = [NewHireReportingRuleMigrations.RecipeFileName],
            StepName = PayrollConstants.NewHireReportingRulesRecipeStepName,
            EntriesName = NewHireReportingRulesRecipeStep.EntriesName,
            NameOf = (_, rule) => rule.Jurisdiction,
        });
        services.AddNavigationProvider<NewHireReportingRulesAdminMenu>();
    }
}
