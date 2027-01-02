using CrestApps.Core.Services;
using CrestApps.OrchardCore.MailingLists.Core;
using CrestApps.OrchardCore.MailingLists.Core.Indexes;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Drivers;
using CrestApps.OrchardCore.MailingLists.Jobs;
using CrestApps.OrchardCore.MailingLists.Migrations;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Navigation;
using CrestApps.OrchardCore.MailingLists.Recipes;
using CrestApps.OrchardCore.Outreach;
using CrestApps.OrchardCore.PersonalData.Core;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Timeline;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes.Events;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.MailingLists;

/// <summary>
/// Registers the Mailing Lists feature: the lists and members, their admin pages, the verification page, the e-mails
/// and their settings, the provider outbox and reconciliation, the consent source, the unsubscribe scope, personal data
/// and the Outreach audience.
/// </summary>
public sealed class Startup : StartupBase
{
    private readonly IShellConfiguration _shellConfiguration;

    /// <summary>
    /// Initializes a new instance of the <see cref="Startup"/> class.
    /// </summary>
    /// <param name="shellConfiguration">The tenant's configuration, for <see cref="MailingListsOptions"/>.</param>
    public Startup(IShellConfiguration shellConfiguration)
    {
        _shellConfiguration = shellConfiguration;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(MailingListsConstants.CollectionName));
        services.Configure<MailingListsOptions>(_shellConfiguration.GetSection(MailingListsOptions.SectionName));

        services.AddMailingListsCore();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<MailingList>, MailingListHandler>());
        services.AddIndexProvider<MailingListIndexProvider>();
        services.AddIndexProvider<MailingListMemberIndexProvider>();
        services.AddDataMigration<MailingListsMigrations>();

        services.AddPermissionProvider<MailingListsPermissionsProvider>();
        services.AddNavigationProvider<MailingListsAdminMenu>();
        services.AddDisplayDriver<MailingList, MailingListDisplayDriver>();
        services.AddDisplayDriver<MailingList, MailingListProviderDisplayDriver>();
        services.AddDisplayDriver<MailingListMember, MailingListMemberDisplayDriver>();

        services
            .AddTemplatedEmailKind(MailingListsConstants.EmailGroup, MailingListsConstants.EmailKinds.Confirm, LocalizationSource.Create<Startup>("Confirm a sign-up"), LocalizationSource.Create<Startup>("{{ Links.Verify }}; {{ Values.* }} and {{ Blocks }} when another feature adds them, such as a welcome offer"))
            .AddTemplatedEmailKind(MailingListsConstants.EmailGroup, MailingListsConstants.EmailKinds.Welcome, LocalizationSource.Create<Startup>("Welcome"), LocalizationSource.Create<Startup>("{{ Values.* }} and {{ Blocks }} when another feature adds them, such as a welcome offer"))
            .AddTemplatedEmailKind(MailingListsConstants.EmailGroup, MailingListsConstants.EmailKinds.Claim, LocalizationSource.Create<Startup>("Confirm the address of a subscriber"), LocalizationSource.Create<Startup>("{{ Links.Verify }}"));
        services.AddTemplatedEmailTemplateSource<MailingListEmailTemplateSource>();
        services.AddSiteDisplayDriver<MailingListEmailSettingsDisplayDriver>();
        services.AddSiteDisplayDriver<MailingListConsentSettingsDisplayDriver>();

        // A recipe event handler is resolved outside the step's scope, so it is a transient with no tenant services.
        services.AddTransient<IRecipeEventHandler, MailingListConsentSettingsRecipeEvents>();
        services.AddSiteSettingsPermission(MailingListsConstants.SettingsGroupId, MailingListsPermissions.ManageMailingListSettings);

        services.AddRecordSource<MailingListMemberRecordSource>();
        services.AddPersonalDataContributor<MailingListPersonalDataContributor>();

        // Outreach reads the subscribed members of a list when a campaign sends to it, and skips a member who left the list
        // after the page was read or while their e-mail waited for the sending address to have room.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IOutreachAudienceSource, MailingListAudienceSource>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IOutreachRecipientPolicy, MailingListMembershipRecipientPolicy>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IOutreachAudienceProvider, MailingListOutreachAudienceProvider>());

        services.AddJob<MailingListSyncJob>(MailingListSyncJob.Name, MailingListSyncJob.Describe)
            .ReplaceBackgroundTask(MailingListSyncJob.Name, "CrestApps.OrchardCore.MailingLists.BackgroundTasks.MailingListSyncBackgroundTask");
        services.AddJob<MailingListReconciliationJob>(MailingListReconciliationJob.Name, MailingListReconciliationJob.Describe)
            .ReplaceBackgroundTask(MailingListReconciliationJob.Name, "CrestApps.OrchardCore.MailingLists.BackgroundTasks.MailingListReconciliationBackgroundTask");
    }
}

/// <summary>
/// Writes every member change on the member's timeline when the Timeline feature is on.
/// </summary>
[RequireFeatures(TimelineConstants.Features.Timeline)]
public sealed class TimelineStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddMailingListMemberObserver<MailingListTimelineObserver>();
        services.AddTimelineAccessProvider<MailingListMemberTimelineAccess>();
    }
}
