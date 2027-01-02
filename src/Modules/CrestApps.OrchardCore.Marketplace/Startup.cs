using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.ModelBinding;
using CrestApps.OrchardCore.Customers.PersonalData;
using CrestApps.OrchardCore.Marketplace.Deployments;
using CrestApps.OrchardCore.Marketplace.Drivers;
using CrestApps.OrchardCore.Marketplace.Handlers;
using CrestApps.OrchardCore.Marketplace.Indexes;
using CrestApps.OrchardCore.Marketplace.Jobs;
using CrestApps.OrchardCore.Marketplace.Migrations;
using CrestApps.OrchardCore.Marketplace.Models;
using CrestApps.OrchardCore.Marketplace.Navigation;
using CrestApps.OrchardCore.Marketplace.Recipes;
using CrestApps.OrchardCore.Marketplace.Services;
using CrestApps.OrchardCore.Marketplace.ViewModels;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Marketplace;

public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        // Vendors, their earnings and payouts live in their own YesSql collection, which has to be declared to be stored.
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(MarketplaceConstants.CollectionName));
        services.AddDataMigration<MarketplaceMigrations>()
            .AddIndexProvider<VendorIndexProvider>()
            .AddIndexProvider<VendorEarningIndexProvider>()
            .AddIndexProvider<VendorPayoutIndexProvider>();
        services.AddScoped<IVendorStore, VendorStore>();
        // The vendor and settings editors post the commission from a number input.
        services.AddInvariantNumberInputs();
        services.AddScoped<ICommercePersonalDataContributor, VendorPersonalDataContributor>();
        services.AddScoped<IVendorEarningStore, VendorEarningStore>();
        services.AddScoped<IVendorPayoutStore, VendorPayoutStore>();
        services.AddScoped<MarketplacePayoutServices>();
        services.AddScoped<MarketplaceService>();
        services.AddScoped<IOrderEventHandler, MarketplaceOrderEventHandler>();
        services.AddJob<MarketplaceJob>(MarketplaceJob.Name, MarketplaceJob.Describe)
            .ReplaceBackgroundTask(MarketplaceJob.Name, "CrestApps.OrchardCore.Marketplace.BackgroundTasks.MarketplaceBackgroundTask");

        services.AddContentPart<VendorPart>()
            .UseDisplayDriver<VendorPartDisplayDriver>();
        services.AddProtectedPartHandler<Handlers.VendorPartHandler>();
        services.AddDisplayDriver<Vendor, VendorDisplayDriver>();
        services.AddDisplayDriver<VendorPayout, VendorPayoutDisplayDriver>();
        services.AddDisplayDriver<VendorEditViewModel, VendorEditDisplayDriver>();
        services.AddSiteDisplayDriver<MarketplaceSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(MarketplaceConstants.SettingsGroupId, MarketplacePermissions.ManageMarketplace);

        services.AddPermissionProvider<MarketplacePermissionProvider>();
        services.AddNavigationProvider<MarketplaceAdminMenu>();
        services.AddNavigationProvider<MarketplaceAccountMenu>();

        services.AddRecipeExecutionStep<VendorsStep>();
        services.AddScoped<IRecipeStep, VendorsRecipeStepSchema>();
        services.AddDeployment<VendorsDeploymentSource, VendorsDeploymentStep, SummaryDeploymentStepDisplayDriver<VendorsDeploymentStep>>();
        services.AddDeploymentStepSchema<VendorsDeploymentStepSchema>();
    }
}

/// <summary>
/// Pays vendors out to their Stripe Connect accounts.
/// </summary>
[Feature(MarketplaceConstants.StripeConnectFeature)]
public sealed class StripeConnectStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<StripeConnectVendorService>();

        // One instance answers as a Disbursements provider and as a vendor payout provider.
        services.AddScoped<StripeConnectPayoutProvider>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IDisbursementProvider, StripeConnectPayoutProvider>(serviceProvider => serviceProvider.GetRequiredService<StripeConnectPayoutProvider>()));
        services.AddScoped<IVendorPayoutProvider>(serviceProvider => serviceProvider.GetRequiredService<StripeConnectPayoutProvider>());
    }
}
