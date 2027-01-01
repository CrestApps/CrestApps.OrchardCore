using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Drivers;
using CrestApps.OrchardCore.Payroll.Migrations;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Navigation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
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
        services.AddNavigationProvider<NewHireReportingRulesAdminMenu>();
    }
}
