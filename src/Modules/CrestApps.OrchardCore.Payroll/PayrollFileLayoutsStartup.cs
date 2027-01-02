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
/// The layouts of the agencies' files: their table, the layouts of the United States, and their page.
/// </summary>
[Feature(PayrollConstants.Features.UnitedStates)]
public sealed class PayrollFileLayoutsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddPayrollFileLayoutsCore();
        services.TryAddScoped<CatalogRecipeSeeder>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<PayrollFileLayout>, PayrollFileLayoutHandler>());
        services.AddDataMigration<PayrollFileLayoutMigrations>()
            .AddIndexProvider<PayrollFileLayoutIndexProvider>();
        services.AddDisplayDriver<PayrollFileLayout, PayrollFileLayoutDisplayDriver>();
        services.AddNavigationProvider<PayrollFileLayoutsAdminMenu>();
        services.AddShippedTaxRecords<PayrollFileLayout, IPayrollFileLayoutManager>(new ShippedTaxRecordsOptions<PayrollFileLayout>
        {
            Id = "file-layouts-us",
            Name = LocalizationSource.Create<PayrollFileLayoutsStartup>("File layouts (United States)"),
            Permission = PayrollPermissions.ManagePaySetup,
            ModuleId = typeof(PayrollFileLayoutsStartup).Assembly.GetName().Name,
            RecipeFileNames = PayrollFileLayoutMigrations.RecipeFileNames,
            StepName = PayrollConstants.PayrollFileLayoutsRecipeStepName,
            EntriesName = PayrollFileLayoutsRecipeStep.EntriesName,
            NameOf = (_, layout) => $"{layout.Name} ({layout.File})",
        });
    }
}
