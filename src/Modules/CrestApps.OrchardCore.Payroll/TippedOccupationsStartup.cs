using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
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
/// The occupations whose tips qualify: the table, the records of the United States, and the page.
/// </summary>
[Feature(PayrollConstants.Features.UnitedStates)]
public sealed class TippedOccupationsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddTippedOccupationsCore();
        services.TryAddScoped<CatalogRecipeSeeder>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TippedOccupation>, TippedOccupationHandler>());
        services.AddDataMigration<TippedOccupationMigrations>()
            .AddIndexProvider<TippedOccupationIndexProvider>();
        services.AddDisplayDriver<TippedOccupation, TippedOccupationDisplayDriver>();
        services.AddNavigationProvider<TippedOccupationsAdminMenu>();
    }
}
