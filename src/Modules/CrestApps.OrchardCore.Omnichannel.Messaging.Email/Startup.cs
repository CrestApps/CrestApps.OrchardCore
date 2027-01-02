using CrestApps.Core.Services;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Http;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.BackgroundTasks;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Deliverability;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.DeliveryEvents;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Deployments;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Drivers;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Endpoints;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Inbound;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Indexes;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Mailbox;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Migrations;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.PersonalData;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Quarantine;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Recipes;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Reports;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Workflows;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using OrchardCore.DataSources;
using OrchardCore.Workflows.Helpers;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Transports;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Webhooks;
using CrestApps.OrchardCore.PersonalData.Core;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Webhooks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore.BackgroundTasks;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email;

/// <summary>
/// Registers email as a channel of the messaging workspace: the channel, its sending transports, the inbound receiver
/// and its sources (provider webhooks and the mailbox reader), the email address capability and editor, the email entry
/// point channel, and the unsubscribe link.
/// </summary>
public sealed class Startup : StartupBase
{
    internal readonly IStringLocalizer S;

    public Startup(IStringLocalizer<Startup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContactMethods();
        services.AddMessagingChannel<EmailMessagingChannel>();

        // The channel resolves its dispatcher lazily: the dispatcher reads the addresses, and the address editor asks the
        // channel registry, so an eager dependency would close a cycle the container cannot report.
        services.AddScoped<IEmailDispatcher, EmailDispatcher>();
        services.AddScoped(sp => new Lazy<IEmailDispatcher>(sp.GetRequiredService<IEmailDispatcher>));
        services.AddScoped<IEmailSecretProtector, EmailSecretProtector>();

        // Bulk mail's unsubscribe link opens the site's e-mail preferences page, where this scope stops all email.
        services.AddUnsubscribeScope<EmailUnsubscribeScopeHandler>();
        services.AddScoped<IEmailOptOutService, EmailOptOutService>();
        services.AddScoped<IEmailWebhookUrls, EmailWebhookUrls>();
        services.AddScoped<EmailConnectionFailures>();
        services.AddScoped<IEmailConnectionTester, EmailConnectionTester>();

        // The ways an address can send. A provider's HTTP API is added by another feature with AddEmailTransport.
        services.AddEmailTransport<OrchardCoreEmailTransport>();
        services.AddEmailTransport<SmtpEmailTransport>();

        // Inbound email, from every source, is committed to the durable provider inbox keyed on its Message-ID before it
        // is processed, so a redelivered email is absorbed rather than recorded and answered twice.
        services.AddScoped<IEmailInboundReceiver, EmailInboundReceiver>();
        services.AddScoped<IProviderWebhookInboxHandler, EmailInboundInboxHandler>();
        services.AddScoped<IOmnichannelEventHandler, EmailReceivedMessagingEventHandler>();
        services.AddScoped<IMessagingInboundHandler, EmailAutomaticReplyInboundHandler>();

        // The provider formats the inbound webhook reads. Another provider is added with AddInboundEmailWebhookParser.
        services.AddInboundEmailWebhookParser<SendGridInboundEmailParser>();
        services.AddInboundEmailWebhookParser<MailgunInboundEmailParser>();
        services.AddInboundEmailWebhookParser<PostmarkInboundEmailParser>();
        services.AddInboundEmailWebhookParser<AmazonSesInboundEmailParser>();
        services.AddInboundEmailWebhookParser<MimeInboundEmailWebhookParser>();
        services.AddInboundEmailWebhookParser<JsonInboundEmailWebhookParser>();
        services.AddScoped<AmazonSnsMessageVerifier>();
        services.AddEgressGuardedHttpClient(AmazonSnsMessageVerifier.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(15));

        // Deliverability: every send is checked against the suppression list and, for bulk mail, against the address's
        // limits and pauses; every outcome is logged, and what providers report later (bounces, complaints, blocks)
        // suppresses addresses, pauses senders and slows mail to receiving domains that push back.
        // The log, the suppression list and the sending state live in a collection of their own, so a high-volume log
        // never shares a document table with the rest of the tenant's content.
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(EmailChannelConstants.DeliverabilityCollectionName));
        services.AddIndexProvider<EmailDeliveryLogIndexProvider>();
        services.AddIndexProvider<EmailSuppressionIndexProvider>();
        services.AddIndexProvider<EmailSendingStateIndexProvider>();
        services.AddDataMigration<EmailDeliverabilityMigrations>();
        services.AddDataMigration<EmailChannelFeatureDependenciesMigrations>();
        services.AddScoped<IEmailDeliveryLog, EmailDeliveryLog>();
        services.AddScoped<IEmailSuppressionList, EmailSuppressionList>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IBulkSendCheck, EmailBulkSendCheck>());
        services.AddScoped<IEmailSendingStateStore, EmailSendingStateStore>();
        services.AddScoped<IEmailSentMessageFinder, EmailSentMessageFinder>();
        services.AddScoped<IEmailSendingGovernor, EmailSendingGovernor>();
        services.AddScoped<IEmailDeliveryEventProcessor, EmailDeliveryEventProcessor>();
        services.AddScoped<IProviderWebhookInboxHandler, EmailDeliveryEventsInboxHandler>();
        services.AddScoped<IOmnichannelSendPacer, EmailSendPacer>();
        services.AddScoped<IAutomatedActivityScreener, EmailSuppressionScreener>();

        // The suppression list answers consent questions too, so every send path that asks whether an address takes
        // email (not only this channel's) leaves out the addresses that bounced or complained. It joins the sources the
        // consent service asks once that service is enabled.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IConsentSource, EmailSuppressionConsentSource>());
        services.AddEmailDeliveryEventParser<SendGridDeliveryEventParser>();
        services.AddEmailDeliveryEventParser<MailgunDeliveryEventParser>();
        services.AddEmailDeliveryEventParser<PostmarkDeliveryEventParser>();
        services.AddEmailDeliveryEventParser<AmazonSesDeliveryEventParser>();
        services.AddEmailDeliveryEventParser<JsonDeliveryEventParser>();
        services.AddSingleton<IBackgroundTask, EmailDeliveryLogPruningBackgroundTask>();
        services.AddNavigationProvider<EmailSuppressionsAdminMenu>();

        // A person's emails, delivery log entries and suppression note are exported and erased with the rest of their data.
        services.AddPersonalDataContributor<EmailPersonalDataContributor>();
        services.AddDisplayDriver<EmailSuppression, EmailSuppressionDisplayDriver>();

        // The suppression list travels between sites, so another site stops sending to the same addresses.
        services.AddRecipeExecutionStep<EmailSuppressionsStep>();
        services.AddScoped<IRecipeStep, EmailSuppressionsRecipeStepSchema>();
        services.AddScoped<ISiteSettingsSchemaDefinition, EmailInboundSettingsSchema>();
        services.AddDeployment<EmailSuppressionsDeploymentSource, EmailSuppressionsDeploymentStep, SummaryDeploymentStepDisplayDriver<EmailSuppressionsDeploymentStep>>();
        services.AddDeploymentStepSchema<EmailSuppressionsDeploymentStepSchema>();

        // A sender over an address's limit is held back in the quarantine with its cause, before anything is stored; a
        // person (or a workflow) releases or dismisses it. Other features quarantine through the same list.
        services.AddIndexProvider<EmailQuarantineIndexProvider>();
        services.AddIndexProvider<EmailInboundSenderWindowIndexProvider>();
        services.AddDataMigration<EmailQuarantineMigrations>();
        services.AddScoped<IEmailInboundSenderWindowStore, EmailInboundSenderWindowStore>();
        services.AddScoped<IInboundSenderThrottle, InboundSenderThrottle>();
        services.AddScoped<IEmailQuarantine, EmailQuarantine>();

        // The e-mails held from a person's addresses are exported and erased with the rest of their data.
        services.AddPersonalDataContributor<EmailQuarantinePersonalDataContributor>();
        services.AddScoped(sp => new Lazy<IEmailInboundReceiver>(sp.GetRequiredService<IEmailInboundReceiver>));
        services.AddScoped<IEmailQuarantineReleaseHandler, ReceiverQuarantineReleaseHandler>();
        services.AddSingleton<IBackgroundTask, EmailQuarantinePruningBackgroundTask>();
        services.AddDisplayDriver<EmailQuarantineItem, EmailQuarantineItemDisplayDriver>();
        services.AddDisplayDriver<OmnichannelChannelEndpoint, EmailInboundThrottleDisplayDriver>();

        // The mailbox reader, for the mail hosts that cannot call a webhook.
        services.AddScoped<IEmailMailboxReader, ImapEmailMailboxReader>();
        services.AddScoped<IEmailMailboxPoller, EmailMailboxPoller>();
        services.AddSingleton<IBackgroundTask, EmailMailboxBackgroundTask>();

        // Email is something an email address does, so it is a capability this feature offers on the email addresses in
        // the address list, with the editor that says how each address sends and receives.
        services.AddOmnichannelAddressCapability(OmnichannelAddressTypes.EmailAddress, OmnichannelConstants.Channels.Email, capability =>
        {
            capability.DisplayName = S["Email"];
            capability.Description = S["Email sent and received on this address in the messaging workspace."];
            capability.CardName = S["Email"];
        });

        services.AddDisplayDriver<OmnichannelChannelEndpoint, EmailAddressSettingsDisplayDriver>();
        services.AddScoped<IChannelEndpointRule, EmailAddressSettingsRule>();

        // A warm-up turned on without a start date (by a recipe or an import) is dated on save, so it ramps up.
        services.AddScoped<IChannelEndpointRule, EmailAddressWarmUpRule>();
        services.AddSiteDisplayDriver<EmailInboundSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(EmailInboundSettingsDisplayDriver.EmailSettingsGroupId, OmnichannelConstants.Permissions.ManageChannelEndpoints);

        // Email is a channel entry points answer: an email entry point says where mail to its addresses goes, with the
        // workspace's distribution and auto-reply settings.
        services.AddEntryPointChannel(OmnichannelConstants.Channels.Email, channel =>
        {
            channel.DisplayName = S["Email"];
            channel.Description = S["Answers email sent to its addresses: routes the conversations to a queue or an agent, with opening hours and auto-replies."];
        });

        // Activities can be loaded and worked on the Email channel.
        services.Configure<ActivityChannelOptions>(options =>
        {
            options.AddChannel(OmnichannelConstants.Channels.Email, entry =>
            {
                entry.DisplayName = S["Email"];
            });
        });
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes.AddEmailInboundWebhookEndpoint();
        routes.AddEmailDeliveryEventsWebhookEndpoint();
    }
}

/// <summary>
/// Starts workflows when an inbound email is quarantined, released or dismissed, and releases or dismisses one from a task.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<EmailQuarantinedEvent, EmailEventDisplayDriver<EmailQuarantinedEvent>>();
        services.AddActivity<QuarantinedEmailDecidedEvent, EmailEventDisplayDriver<QuarantinedEmailDecidedEvent>>();
        services.AddActivity<ReleaseQuarantinedEmailTask, EmailTaskDisplayDriver<ReleaseQuarantinedEmailTask>>();
        services.AddActivity<DismissQuarantinedEmailTask, EmailTaskDisplayDriver<DismissQuarantinedEmailTask>>();
        services.AddScoped<IEmailQuarantineObserver, EmailQuarantineWorkflowObserver>();
    }
}

/// <summary>
/// Describes the email channel's workflow activities to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<EmailQuarantinedEventSchema>()
            .AddWorkflowActivitySchema<QuarantinedEmailDecidedEventSchema>()
            .AddWorkflowActivitySchema<ReleaseQuarantinedEmailTaskSchema>()
            .AddWorkflowActivitySchema<DismissQuarantinedEmailTaskSchema>();
    }
}

/// <summary>
/// Exposes the inbound quarantine as the Email data source, for reports and data pipelines.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddDataSource<EmailReportDataSource>()
            .AddScoped<IEmailReportDataSet, EmailQuarantineDataSet>();
    }
}
