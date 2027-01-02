using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.Controllers;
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
/// The limits of garnishment orders: their table, the federal ones, and their page.
/// </summary>
[Feature(PayrollConstants.Features.Garnishments)]
public sealed class GarnishmentLimitsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<CatalogRecipeSeeder>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<GarnishmentLimit>, GarnishmentLimitHandler>());
        services.AddDataMigration<GarnishmentLimitMigrations>()
            .AddIndexProvider<GarnishmentLimitIndexProvider>();
        services.AddDisplayDriver<GarnishmentLimit, GarnishmentLimitDisplayDriver>();
        services.AddNavigationProvider<GarnishmentLimitsAdminMenu>();
        services.AddShippedTaxRecords<GarnishmentLimit, IGarnishmentLimitManager>(new ShippedTaxRecordsOptions<GarnishmentLimit>
        {
            Id = "garnishment-limits-us",
            Name = LocalizationSource.Create<GarnishmentLimitsStartup>("Garnishment limits (United States)"),
            Permission = PayrollPermissions.ManagePaySetup,
            ModuleId = typeof(GarnishmentLimitsStartup).Assembly.GetName().Name,
            RecipeFileNames = [GarnishmentLimitMigrations.RecipeFileName],
            StepName = PayrollConstants.GarnishmentLimitsRecipeStepName,
            EntriesName = GarnishmentLimitsRecipeStep.EntriesName,
            NameOf = (localizerFactory, limit) => GarnishmentLimitsController.NameOf(limit, localizerFactory.Create(typeof(GarnishmentLimitsController))),
        });
    }
}
