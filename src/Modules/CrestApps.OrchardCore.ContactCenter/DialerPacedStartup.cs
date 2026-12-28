using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Core.Services.Retention;
using CrestApps.OrchardCore.ContactCenter.Indexes;
using CrestApps.OrchardCore.ContactCenter.Jobs;
using CrestApps.OrchardCore.ContactCenter.Migrations;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContactCenter;

/// <summary>
/// Registers the compliance-gated Power, Progressive and Predictive paced dialing strategies, scheduled pacing, and the
/// timings, limits and pacing statistics Predictive dialing is sized from.
/// </summary>
/// <remarks>
/// Predictive dialing is part of this feature rather than a feature of its own: what a Predictive profile may do beyond
/// one call per reserved agent is decided by the profile's pacing model, whose safeguards (an enforced abandonment cap,
/// the abandoned-call message and a target below the cap) are validated on every save, import and deployment.
/// </remarks>
[Feature(ContactCenterConstants.Feature.DialerPaced)]
public sealed class DialerPacedStartup : StartupBase
{
    private readonly IShellConfiguration _shellConfiguration;
    private readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DialerPacedStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="shellConfiguration">The tenant configuration the predictive dialing options are bound from.</param>
    public DialerPacedStartup(
        IStringLocalizer<DialerPacedStartup> stringLocalizer,
        IShellConfiguration shellConfiguration)
    {
        _shellConfiguration = shellConfiguration;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddScoped<IDialerStrategy, PowerDialerStrategy>()
            .AddScoped<IDialerStrategy, ProgressiveDialerStrategy>()
            .AddScoped<IDialerStrategy, PredictiveDialerStrategy>()
            .AddScoped<IContactCenterFeatureLifecycleParticipant>(serviceProvider =>
                new ContactCenterFeatureWorkLifecycleParticipant(
                    ContactCenterConstants.Feature.DialerPaced,
                    serviceProvider.GetRequiredService<IContactCenterFeatureWorkManager>(),
                    serviceProvider.GetRequiredService<IOptions<ContactCenterFeatureLifecycleOptions>>()));

        // Predictive dialing's timings and limits, and the measurements its pacing is sized from.
        services
            .AddOptions<ContactCenterPredictiveDialingOptions>()
            .Bind(_shellConfiguration.GetSection(ContactCenterPredictiveDialingOptions.SectionName))
            .ValidateOnStart();

        services.AddSingleton<IValidateOptions<ContactCenterPredictiveDialingOptions>, ContactCenterPredictiveDialingOptionsValidator>();

        // Event-driven pacing of the modes that reserve an agent before each call: a campaign is paced as soon as an agent
        // may be free for it or work arrives, rather than waiting for the minute dialer pacing task, which stays as the
        // backstop. Only the timing changes; each cycle applies the profile's own limits.
        services
            .AddOptions<ContactCenterDialerPacingOptions>()
            .Bind(_shellConfiguration.GetSection(ContactCenterDialerPacingOptions.SectionName))
            .Validate(
                options => options.Debounce > TimeSpan.Zero &&
                    options.LockExpiration > TimeSpan.Zero &&
                    options.LockRetryDelay > TimeSpan.Zero &&
                    options.LockRetryDelay < options.LockExpiration &&
                    options.CycleTimeout > TimeSpan.Zero &&
                    options.StalledAfter > TimeSpan.Zero,
                $"'{ContactCenterDialerPacingOptions.SectionName}' timings must be greater than zero, and 'LockRetryDelay' must be shorter than 'LockExpiration'.")
            .ValidateOnStart();

        services
            .AddSingleton<IDialerPacingScheduler, DialerPacingScheduler>()
            .AddScoped<IContactCenterEventHandler, DialerPacingTriggerHandler>();

        // The record of every pacing cycle, written on a scope of its own so a cycle that is rolled back or cut short is on
        // record too, and the heartbeat, report and dashboard banner read from it. What a cycle decided is gathered from the
        // events it publishes, so the publisher is wrapped to hand them to the scope's observation.
        services
            .AddScoped<IDialerPacingCycleStore, DialerPacingCycleStore>()
            .AddIndexProvider<DialerPacingCycleIndexProvider>()
            .AddDataMigration<DialerPacingCycleIndexMigrations>()
            .AddScoped<IContactCenterRetentionPolicy, DialerPacingCycleRetentionPolicy>()
            .AddScoped<DialerPacingCycleObservation>()
            .AddScoped<IDialerPacingCycleRecorder, DialerPacingCycleRecorder>()
            .AddScoped<IDialerPacingHealthService, DialerPacingHealthService>()
            .AddScoped<IDialerPacingBannerService, DialerPacingBannerService>();

        ObservePublishedEvents(services);

        services
            .AddSingleton<DialerPacingStatisticsCache>()
            .AddScoped<IDialerPacingStatisticsProvider, InteractionEventDialerPacingStatisticsProvider>();

        // Over-dialing: calls placed without a reserved agent, an agent claimed when a person answers, the pacing record
        // that keeps racing nodes within the calculated calls in flight, and the event-driven pacing that runs it. Only a
        // Predictive profile on the over-dial pacing model uses any of it, and validation holds such a profile to an
        // enforced abandonment cap, the abandoned-call message and a target below the cap.
        services
            .AddScoped<IPredictiveOverDialPacer, PredictiveOverDialPacer>()
            .AddScoped<IPredictiveAgentConnector, PredictiveAgentConnector>()
            .AddScoped<IPredictiveSystemDialAuthorizer, PredictiveSystemDialAuthorizer>()
            .AddSingleton<IPredictivePacingScheduler, PredictivePacingScheduler>()
            .AddScoped<IContactCenterEventHandler, PredictivePacingTriggerHandler>()
            .AddScoped<IPredictivePacingStateStore, PredictivePacingStateStore>()
            .AddIndexProvider<PredictivePacingStateIndexProvider>()
            .AddDataMigration<PredictivePacingStateIndexMigrations>();

        services.TryAddSingleton<DialerHoldBackWarnings>();
        services.AddJob<DialerPacingJob>(DialerPacingJob.Name, DialerPacingJob.Describe)
            .ReplaceBackgroundTask(DialerPacingJob.Name, "CrestApps.OrchardCore.ContactCenter.BackgroundTasks.DialerPacingBackgroundTask");

        services.Configure<ActivityBatchSourceOptions>(options =>
        {
            options.AddSource(ActivitySources.PowerDial, entry =>
            {
                entry.DisplayName = S["Power dial batch"];
                entry.Description = S["Loads unassigned activities the dialer dials automatically for available agents."];
                entry.RequiresUserAssignment = false;
                entry.ShowInCreationPicker = false;
            });
        });

        // The paced modes are stored on the activities of a dialer load whose profile uses them, so the Dialer
        // source filter matches them too.
        services.Configure<ActivitySourceOptions>(options =>
        {
            options.AddSource(ActivitySources.Dialer, entry =>
            {
                entry.Matches(ActivitySources.PowerDial, ActivitySources.ProgressiveDial, ActivitySources.PredictiveDial);
            });
        });
    }

    /// <summary>
    /// Wraps the registered event publisher so each event a pacing cycle publishes reaches the scope's
    /// <see cref="DialerPacingCycleObservation"/>. The base feature registers the publisher before this feature runs, so
    /// it is found and wrapped here; without one there is nothing to wrap.
    /// </summary>
    /// <param name="services">The tenant's service collection.</param>
    internal static void ObservePublishedEvents(IServiceCollection services)
    {
        var descriptor = services.LastOrDefault(candidate =>
            candidate.ServiceType == typeof(IContactCenterEventPublisher) &&
            !candidate.IsKeyedService);

        if (descriptor?.ImplementationType is not { } publisherType)
        {
            return;
        }

        services.Remove(descriptor);
        services.AddScoped<IContactCenterEventPublisher>(serviceProvider => new DialerPacingCycleObservingEventPublisher(
            (IContactCenterEventPublisher)ActivatorUtilities.CreateInstance(serviceProvider, publisherType),
            serviceProvider.GetRequiredService<DialerPacingCycleObservation>()));
    }
}
