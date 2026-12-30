using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.ModelBinding;
using CrestApps.OrchardCore.Marketing.Drivers;
using CrestApps.OrchardCore.Marketing.Handlers;
using CrestApps.OrchardCore.Marketing.Indexes;
using CrestApps.OrchardCore.Marketing.Jobs;
using CrestApps.OrchardCore.Marketing.Migrations;
using CrestApps.OrchardCore.Marketing.Models;
using CrestApps.OrchardCore.Marketing.Navigation;
using CrestApps.OrchardCore.Marketing.Outreach;
using CrestApps.OrchardCore.Marketing.Services;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Marketing.ViewModels;
using CrestApps.OrchardCore.PersonalData.Core;
using Fluid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Marketing;

public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddInvariantNumberInputs();

        // Purchases, segments and campaigns live in their own YesSql collection, which has to be declared to be stored.
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(MarketingConstants.CollectionName));
        services.AddDataMigration<MarketingFeatureDependenciesMigrations>();
        services.AddDataMigration<MarketingMigrations>()
            .AddIndexProvider<MarketingIndexProvider>()
            .AddIndexNumberReading()
            .AddIndexProvider<SegmentIndexProvider>()
            .AddIndexProvider<CampaignIndexProvider>();
        services.AddScoped<ICustomerPurchasesStore, CustomerPurchasesStore>();
        services.AddScoped<ISegmentStore, SegmentStore>();
        services.AddScoped<ICampaignStore, CampaignStore>();
        services.AddScoped<CustomerPurchasesService>();
        services.AddPersonalDataContributor<MarketingPersonalDataContributor>();
        services.AddSignedLinks();
        services.AddScoped<CampaignService>();
        services.AddScoped<CampaignProgressReader>();
        services.AddConsent();

        // Campaigns are sent by the outreach engine: the segment is the audience, the campaign's Liquid the template,
        // and the run's progress is copied back onto the campaign. The e-mails go out through the Email Messaging Channel.
        services
            .AddOutreachAudienceSource<MarketingSegmentAudienceSource>()
            .AddOutreachTemplateRenderer<MarketingCampaignTemplateRenderer>()
            .AddOutreachRunObserver<MarketingCampaignRunObserver>();
        services.AddScoped<IOrderEventHandler, CustomerPurchasesOrderHandler>();
        services.AddJob<MarketingJob>(MarketingJob.Name, MarketingJob.Describe)
            .ReplaceBackgroundTask(MarketingJob.Name, "CrestApps.OrchardCore.Marketing.BackgroundTasks.MarketingBackgroundTask");

        services.AddPermissionProvider<MarketingPermissionProvider>();
        services.AddNavigationProvider<MarketingAdminMenu>();
        services.AddDisplayDriver<Segment, SegmentDisplayDriver>();
        services.AddDisplayDriver<Campaign, CampaignDisplayDriver>();
        services.AddDisplayDriver<SegmentEditViewModel, SegmentEditDisplayDriver>();
        services.AddDisplayDriver<CampaignEditViewModel, CampaignEditDisplayDriver>();
    }
}
