using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Attachments;
using CrestApps.OrchardCore.Core.ModelBinding;
using CrestApps.OrchardCore.Expenses.Core.Indexes;
using CrestApps.OrchardCore.Expenses.Drivers;
using CrestApps.OrchardCore.Expenses.Integrations;
using CrestApps.OrchardCore.Expenses.Migrations;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Navigation;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.PersonalData.Core;
using CrestApps.OrchardCore.Projects;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Expenses;

/// <summary>
/// Registers expense categories, policies, mileage rates and reports, their pages, receipts and settings.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddInvariantNumberInputs();
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(ExpensesConstants.CollectionName));
        services.AddExpensesCore();
        services.AddPermissionProvider<ExpensesPermissionsProvider>();
        services.AddIndexProvider<ExpenseReportIndexProvider>();
        services.AddIndexProvider<ExpenseItemIndexProvider>();
        services.AddIndexProvider<ExpenseCategoryIndexProvider>();
        services.AddIndexProvider<ExpensePolicyIndexProvider>();
        services.AddIndexProvider<MileageRateIndexProvider>()
            .AddIndexNumberReading();
        services.AddDataMigration<ExpensesMigrations>();
        services.AddDisplayDriver<ExpenseReport, ExpenseReportDisplayDriver>();
        services.AddDisplayDriver<ExpenseCategory, ExpenseCategoryDisplayDriver>();
        services.AddDisplayDriver<ExpensePolicy, ExpensePolicyDisplayDriver>();
        services.AddDisplayDriver<MileageRate, MileageRateDisplayDriver>();
        services.AddSiteDisplayDriver<ExpenseSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(ExpensesConstants.SettingsGroupId, ExpensesPermissions.ManageExpensePolicies);
        services.AddNavigationProvider<ExpensesAdminMenu>();
        services.AddAttachmentAccessProvider<ExpenseReceiptAccess>();
        services.AddScoped<ExpenseReferenceAccess>();
        services.AddScoped<ExpenseReportPageBuilder>();
        services.AddPersonalDataContributor<ExpensePersonalDataContributor>();
    }
}

/// <summary>
/// Provides the Expenses permissions.
/// </summary>
internal sealed class ExpensesPermissionsProvider : IPermissionProvider
{
    /// <inheritdoc/>
    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult<IEnumerable<Permission>>(ExpensesPermissions.All);

    /// <inheritdoc/>
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        =>
        [
            new PermissionStereotype
            {
                Name = global::OrchardCore.OrchardCoreConstants.Roles.Administrator,
                Permissions = ExpensesPermissions.All,
            },
        ];
}
