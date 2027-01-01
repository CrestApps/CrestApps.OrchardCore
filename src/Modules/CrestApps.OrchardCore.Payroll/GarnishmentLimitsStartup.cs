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
    }
}
