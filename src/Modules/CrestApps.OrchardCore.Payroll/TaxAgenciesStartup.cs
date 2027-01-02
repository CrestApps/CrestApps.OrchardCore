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
/// The agencies payroll taxes are paid to and the legal holidays that move a deposit: their tables, the records of the
/// United States and their pages.
/// </summary>
[Feature(PayrollConstants.Features.Payroll)]
public sealed class TaxAgenciesStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<CatalogRecipeSeeder>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TaxAgency>, TaxAgencyHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TaxHoliday>, TaxHolidayHandler>());
        services.AddDataMigration<TaxAgencyMigrations>()
            .AddIndexProvider<TaxAgencyIndexProvider>()
            .AddIndexProvider<TaxHolidayIndexProvider>();
        services.AddDisplayDriver<TaxAgency, TaxAgencyDisplayDriver>();
        services.AddDisplayDriver<TaxHoliday, TaxHolidayDisplayDriver>();
        services.AddNavigationProvider<TaxAgenciesAdminMenu>();
        services.AddShippedTaxRecords<TaxAgency, ITaxAgencyManager>(new ShippedTaxRecordsOptions<TaxAgency>
        {
            Id = "tax-agencies-us",
            Name = LocalizationSource.Create<TaxAgenciesStartup>("Tax agencies (United States)"),
            Permission = PayrollPermissions.ManagePaySetup,
            ModuleId = typeof(TaxAgenciesStartup).Assembly.GetName().Name,
            RecipeFileNames = [TaxAgencyMigrations.RecipeFileName],
            StepName = PayrollConstants.TaxAgenciesRecipeStepName,
            EntriesName = TaxAgenciesRecipeStep.EntriesName,
            NameOf = (_, agency) => agency.Name,
        });
        services.AddShippedTaxRecords<TaxHoliday, ITaxHolidayManager>(new ShippedTaxRecordsOptions<TaxHoliday>
        {
            Id = "tax-holidays-us",
            Name = LocalizationSource.Create<TaxAgenciesStartup>("Tax holidays (United States)"),
            Permission = PayrollPermissions.ManagePaySetup,
            ModuleId = typeof(TaxAgenciesStartup).Assembly.GetName().Name,
            RecipeFileNames = [TaxAgencyMigrations.RecipeFileName],
            StepName = PayrollConstants.TaxHolidaysRecipeStepName,
            EntriesName = TaxHolidaysRecipeStep.EntriesName,
            NameOf = (_, holiday) => holiday.Name,
        });
    }
}
