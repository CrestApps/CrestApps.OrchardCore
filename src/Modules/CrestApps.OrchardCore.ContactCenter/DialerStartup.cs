using CrestApps.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Core.Services.Retention;
using CrestApps.OrchardCore.ContactCenter.Deployments.Sources;
using CrestApps.OrchardCore.ContactCenter.Deployments.Steps;
using CrestApps.OrchardCore.ContactCenter.Drivers;
using CrestApps.OrchardCore.ContactCenter.Handlers;
using CrestApps.OrchardCore.ContactCenter.Indexes;
using CrestApps.OrchardCore.ContactCenter.Jobs;
using CrestApps.OrchardCore.ContactCenter.Migrations;
using CrestApps.OrchardCore.ContactCenter.Recipes;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.ContactCenter.Workflows.Drivers;
using CrestApps.OrchardCore.ContactCenter.Workflows.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Telephony;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.ContactCenter;

/// <summary>
/// Registers the Contact Center Outbound Dialer feature: dialing profiles and their administration, callbacks,
/// agent-driven activity batch sources, and the mandatory eligibility and suppression compliance gate evaluated
/// before every outbound dialing attempt.
/// </summary>
[Feature(ContactCenterConstants.Feature.Dialer)]
public sealed class DialerStartup : StartupBase
{
    private readonly IStringLocalizer S;
    private readonly IShellConfiguration _shellConfiguration;

    public DialerStartup(
        IStringLocalizer<DialerStartup> stringLocalizer,
        IShellConfiguration shellConfiguration)
    {
        S = stringLocalizer;
        _shellConfiguration = shellConfiguration;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddScoped<IDialerProfileStore, DialerProfileStore>()
            .AddScoped<IDialerProfileManager, DialerProfileManager>()
            .AddScoped<ICallbackRequestStore, CallbackRequestStore>()
            .AddScoped<ICallbackRequestManager, CallbackRequestManager>()
            .AddScoped<ILeadConversionRepointer, CallbackLeadConversionRepointer>()
            .AddScoped<IContactCenterRetentionPolicy, CallbackRequestRetentionPolicy>()
            .AddScoped<IDialerService, DialerService>()
            .AddScoped<IActivityDialerContributor, ContactCenterActivityDialerContributor>()
            // The next attempt of a campaign record -- from a disposition's "Try again" action or a workflow -- goes
            // back into the campaign's queue with the profile that dialed the first, so the dialer calls it again.
            .AddScoped<IFollowUpActivityHandler, DialerFollowUpActivityHandler>()
            .AddScoped<IDialerRetryScheduler, DialerRetryScheduler>()
            .AddScoped<IDialerStrategyResolver, DialerStrategyResolver>()
            .AddScoped<IContactCenterFeatureLifecycleParticipant>(serviceProvider =>
                new ContactCenterFeatureWorkLifecycleParticipant(
                    ContactCenterConstants.Feature.Dialer,
                    serviceProvider.GetRequiredService<IContactCenterFeatureWorkManager>(),
                    serviceProvider.GetRequiredService<IOptions<ContactCenterFeatureLifecycleOptions>>()));

        // This feature owns callbacks and dialer profiles, so it replaces the defaults the base feature
        // registered for tenants that do not have it.
        services.Replace(ServiceDescriptor.Scoped<ICallbackService, CallbackService>());
        services.Replace(ServiceDescriptor.Scoped<IDialerProfileReader, DialerProfileManagerReader>());

        services
            .AddScoped<ICatalogEntryHandler<DialerProfile>, DialerProfileHandler>()
            .AddIndexProvider<DialerProfileIndexProvider>()
            .AddDataMigration<DialerProfileIndexMigrations>()
            .AddIndexProvider<CallbackRequestIndexProvider>()
            .AddDataMigration<CallbackRequestIndexMigrations>();

        // Callers wait on these jobs, so they go on two minutes after the server of a run stopped.
        services.AddFastJobRecovery();
        services.AddJob<CallbackDispatchJob>(CallbackDispatchJob.Name, CallbackDispatchJob.Describe)
            .ReplaceBackgroundTask(CallbackDispatchJob.Name, "CrestApps.OrchardCore.ContactCenter.BackgroundTasks.CallbackDispatchBackgroundTask");

        services.Configure<ActivityBatchSourceOptions>(options =>
        {
            options.AddSource(ActivitySources.Dialer, entry =>
            {
                entry.DisplayName = S["Dialer"];
                entry.Description = S["Loads unassigned activities and applies the selected dialer profile when the batch is loaded."];
                entry.RequiresUserAssignment = false;
            });

            options.AddSource(ActivitySources.PreviewDial, entry =>
            {
                entry.DisplayName = S["Preview dial batch"];
                entry.Description = S["Loads unassigned activities the dialer offers to agents one at a time for review before dialing."];
                entry.RequiresUserAssignment = false;
                entry.ShowInCreationPicker = false;
            });

        });

        // A dialer activity load never stores "Dialer" on its activities: each one gets the dialer profile's mode,
        // which is Preview unless Paced Dialing adds its modes. "Dialer" is still matched for activities saved
        // before the per-mode values existed. Callbacks are scheduled by the callback service registered above.
        services.Configure<ActivitySourceOptions>(options =>
        {
            options.AddSource(ActivitySources.Dialer, entry =>
            {
                entry.DisplayName = S["Dialer"];
                entry.Matches(ActivitySources.PreviewDial);
            });

            options.AddSource(ActivitySources.Callback, entry =>
            {
                entry.DisplayName = S["Callback"];
            });
        });

        // Outbound dialer administration screens.
        services.AddDisplayDriver<DialerProfile, DialerProfileDisplayDriver>();
        services.AddNavigationProvider<ContactCenterDialerAdminMenu>();

        // Mandatory eligibility and suppression gate evaluated before outbound dialing attempts.
        services
            .AddOptions<ContactCenterComplianceOptions>()
            .Bind(_shellConfiguration.GetSection("CrestApps:ContactCenter:Compliance"))
            .Validate(
                options => options.AbandonmentRollingWindowMinutes is >= 1 and <= 1440,
                "The Contact Center abandonment rolling window must be between 1 and 1440 minutes.")
            .ValidateOnStart();

        services
            .AddOptions<ManualDialingComplianceOptions>()
            .Bind(_shellConfiguration.GetSection("CrestApps:ContactCenter:Compliance:ManualDialing"))
            .Validate(
                options => !options.EnforceCallingWindow || !string.IsNullOrWhiteSpace(options.CallingCalendarId),
                "Manual dialing calling-window enforcement requires a calling calendar id.")
            .ValidateOnStart();

        // The eligibility service reads a contact's current number through the accessor; registering it here
        // keeps the dialer working on a tenant that has no CRM feature enabled.
        services.AddContactMethods();

        services
            .AddScoped<IDialerAbandonmentPolicyService, DefaultDialerAbandonmentPolicyService>()
            // The live answers and abandoned calls the cap is measured against, counted from the event log.
            .AddScoped<IDialerAbandonmentStatisticsProvider, InteractionEventDialerAbandonmentStatisticsProvider>()
            .AddScoped<IDialerEligibilityService, DefaultDialerEligibilityService>()
            .AddScoped<IProviderCommandDispatchValidator, DialerProviderCommandDispatchValidator>()
            .AddScoped<IDialerAttemptCompensationService, DialerAttemptCompensationService>()
            .AddScoped<IDialerAttemptService, DialerAttemptService>()
            .AddScoped<IOutboundCallScreener, ContactCenterManualCallScreener>()
            // The same compliance policy, applied to calls the platform places on its own. Registered here
            // rather than with the voice feature because this is where that policy is configured: without the
            // dialer there are no screeners for it to consult and it would have nothing to ask.
            .AddScoped<IAutomatedActivityScreener, AutomatedVoiceCallScreener>();
    }
}

/// <summary>
/// Registers the deployment steps that export the dialer profiles owned by the dialer feature.
/// </summary>
[Feature(ContactCenterConstants.Feature.Dialer)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DialerDeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<ContactCenterDialerProfileDeploymentSource, ContactCenterDialerProfileDeploymentStep>();
    }
}

/// <summary>
/// Registers the recipe steps that import the dialer profiles owned by the dialer feature.
/// </summary>
[Feature(ContactCenterConstants.Feature.Dialer)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class DialerRecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<ContactCenterDialerProfileStep>();
    }
}

/// <summary>
/// Registers the Schedule Callback workflow task, available only when both Orchard Core Workflows and the
/// Dialer feature are enabled so the required callback service is always resolvable.
/// </summary>
[Feature(ContactCenterConstants.Feature.Dialer)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class ContactCenterDialerWorkflowsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<ScheduleCallbackTask, ScheduleCallbackTaskDisplayDriver>();
        services.AddActivity<ScheduleDialerRetryTask, ScheduleDialerRetryTaskDisplayDriver>();
    }
}
