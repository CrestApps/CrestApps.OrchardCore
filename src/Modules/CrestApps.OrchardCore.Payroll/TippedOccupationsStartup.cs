using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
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
        services.AddShippedTaxRecords<TippedOccupation, ITippedOccupationManager>(new ShippedTaxRecordsOptions<TippedOccupation>
        {
            Id = "tipped-occupations-us",
            Name = LocalizationSource.Create<TippedOccupationsStartup>("Tipped occupations (United States)"),
            Permission = PayrollPermissions.ManagePaySetup,
            ModuleId = typeof(TippedOccupationsStartup).Assembly.GetName().Name,
            RecipeFileNames = [TippedOccupationMigrations.RecipeFileName],
            StepName = PayrollConstants.TippedOccupationsRecipeStepName,
            EntriesName = TippedOccupationsRecipeStep.EntriesName,
            NameOf = (_, occupation) => $"{occupation.Code} {occupation.Title}",
        });
        services.AddNavigationProvider<TippedOccupationsAdminMenu>();
    }
}
