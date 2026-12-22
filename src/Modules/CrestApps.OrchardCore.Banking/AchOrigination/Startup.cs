using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.AuditTrail;
using CrestApps.OrchardCore.Banking.AchOrigination.Core;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Handlers;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Deployments;
using CrestApps.OrchardCore.Banking.AchOrigination.Drivers;
using CrestApps.OrchardCore.Banking.AchOrigination.Indexes;
using CrestApps.OrchardCore.Banking.AchOrigination.Migrations;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Navigation;
using CrestApps.OrchardCore.Banking.AchOrigination.Recipes;
using CrestApps.OrchardCore.Banking.AchOrigination.Reports;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.ViewModels;
using CrestApps.OrchardCore.Banking.AchOrigination.Workflows;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Core.FileStorage;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Reports;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Banking.AchOrigination;

/// <summary>
/// Registers originators, the record of ACH files, their encrypted store, returns and notices of change, and their pages.
/// </summary>
[Feature(AchOriginationConstants.Features.AchOrigination)]
public sealed class Startup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(AchOriginationConstants.CollectionName));
        services.AddDataMigration<AchOriginationMigrations>()
            .AddIndexProvider<AchOriginatedFileIndexProvider>()
            .AddIndexProvider<AchOriginatedEntryIndexProvider>()
            .AddIndexProvider<AchReturnItemIndexProvider>();

        services.AddAchOriginationCore();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<AchOriginatorProfile>, AchOriginatorProfileHandler>());
        services.AddHttpContextAccessor();
        services.AddTenantFileStore<IAchFileContentStore>(
            AchOriginationConstants.FileStoreFolder,
            configurationSection: null,
            (serviceProvider, fileStore) => new AchFileContentStore(new EncryptedFileStore(fileStore, serviceProvider.GetRequiredService<IDataProtectionProvider>(), AchOriginationConstants.FileProtectionPurpose)));
        services.AddAchOriginationObserver<AchOriginationRecorder>();

        services.AddDisplayDriver<AchOriginatorProfile, AchOriginatorProfileDisplayDriver>();
        services.AddDisplayDriver<AchOriginatedFile, AchOriginatedFileDisplayDriver>();
        services.AddDisplayDriver<AchOriginatedEntry, AchOriginatedEntryDisplayDriver>();
        services.AddDisplayDriver<AchReturnItem, AchReturnItemDisplayDriver>();
        services.AddDisplayDriver<AchFileRejectViewModel, AchFileRejectDisplayDriver>();
        services.AddDisplayDriver<AchReturnsImportViewModel, AchReturnsImportDisplayDriver>();
        services.AddDisplayDriver<AchReturnReviewViewModel, AchReturnReviewDisplayDriver>();
        services.AddDisplayDriver<AchReturnPaymentViewModel, AchReturnPaymentDisplayDriver>();
        services.AddDisplayDriver<BankAccount, BankAccountOriginatorDisplayDriver>();
        services.AddSiteDisplayDriver<AchOriginationSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(AchOriginationConstants.SettingsGroupId, AchOriginationPermissions.ManageAchOriginators);
        services.AddPermissionProvider<AchOriginationPermissionProvider>();
        services.AddNavigationProvider<AchOriginationAdminMenu>();
    }
}
