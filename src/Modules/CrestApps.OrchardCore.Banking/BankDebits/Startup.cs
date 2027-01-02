using CrestApps.OrchardCore.Banking.BankDebits.Core;
using CrestApps.OrchardCore.Banking.BankDebits.Drivers;
using CrestApps.OrchardCore.Banking.BankDebits.Indexes;
using CrestApps.OrchardCore.Banking.BankDebits.Migrations;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Navigation;
using CrestApps.OrchardCore.Banking.BankDebits.Services;
using CrestApps.OrchardCore.Banking.BankDebits.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Banking.BankDebits;

/// <summary>
/// Registers bank debits.
/// </summary>
[Feature(BankDebitsConstants.Features.BankDebits)]
public sealed class Startup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<StoreCollectionOptions>(options =>
        {
            options.Collections.Add(BankDebitsConstants.CollectionName);
            options.Collections.Add(BankDebitsConstants.WorkCollectionName);
        });
        services.AddDataMigration<BankDebitsMigrations>()
            .AddIndexProvider<BankDebitIndexProvider>()
            .AddIndexProvider<BankAccountCheckIndexProvider>();

        services.AddBankDebitsCore();
        services.AddHttpContextAccessor();
        services.AddJob<BankDebitWorkJob>(BankDebitWorkJob.Name, BankDebitWorkJob.Describe)
            .ReplaceBackgroundTask(BankDebitWorkJob.Name, "CrestApps.OrchardCore.Banking.BankDebits.Services.BankDebitWorkBackgroundTask");
        services.AddJob<BankDebitClearingJob>(BankDebitClearingJob.Name, BankDebitClearingJob.Describe)
            .ReplaceBackgroundTask(BankDebitClearingJob.Name, "CrestApps.OrchardCore.Banking.BankDebits.Services.BankDebitClearingBackgroundTask");

        services.AddDisplayDriver<BankDebit, BankDebitDisplayDriver>();
        services.AddDisplayDriver<BankDebitFileViewModel, BankDebitFileDisplayDriver>();
        services.AddDisplayDriver<BankDebitReviewViewModel, BankDebitReviewDisplayDriver>();
        services.AddSiteDisplayDriver<BankDebitSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(BankDebitsConstants.SettingsGroupId, BankDebitsPermissions.ManageBankDebits);
        services.AddPermissionProvider<BankDebitsPermissionProvider>();
        services.AddNavigationProvider<BankDebitsAdminMenu>();
    }
}
