using CrestApps.Core.Services;
using CrestApps.OrchardCore.Configuration;
using CrestApps.OrchardCore.Core.ModelBinding;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Telephony.Core.Models;
using CrestApps.OrchardCore.Telephony.Core.Services;
using CrestApps.OrchardCore.Telephony.Drivers;
using CrestApps.OrchardCore.Telephony.Endpoints;
using CrestApps.OrchardCore.Telephony.Filters;
using CrestApps.OrchardCore.Telephony.Handlers;
using CrestApps.OrchardCore.Telephony.Hubs;
using CrestApps.OrchardCore.Telephony.Indexes;
using CrestApps.OrchardCore.Telephony.Jobs;
using CrestApps.OrchardCore.Telephony.Migrations;
using CrestApps.OrchardCore.Telephony.Models;
using CrestApps.OrchardCore.Telephony.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Compliance.Redaction;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.FileStorage.FileSystem;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Telephony;

/// <summary>
/// Registers the provider-agnostic telephony services, settings, and SignalR hub.
/// </summary>
public sealed class Startup : StartupBase
{
    private readonly IShellConfiguration _shellConfiguration;

    /// <summary>
    /// Initializes a new instance of the <see cref="Startup"/> class.
    /// </summary>
    /// <param name="shellConfiguration">The shell configuration used to bind Telephony options.</param>
    public Startup(IShellConfiguration shellConfiguration)
    {
        _shellConfiguration = shellConfiguration;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddInvariantNumberInputs();

        services.ValidateTenantOptionsOnActivation();

        services
            .AddOptions<TelephonyCommandOptions>()
            .Bind(_shellConfiguration.GetSection("CrestApps_Telephony:Commands"))
            .Validate(
                options => options.Timeout >= TimeSpan.FromSeconds(TelephonyCommandOptions.MinimumTimeoutSeconds) &&
                    options.Timeout <= TimeSpan.FromSeconds(TelephonyCommandOptions.MaximumTimeoutSeconds),
                "The Telephony command timeout must be between one second and two minutes.")
            .ValidateOnStart();

        services
            .AddOptions<TelephonyCoordinationOptions>()
            .Bind(_shellConfiguration.GetSection("CrestApps_Telephony:Coordination"))
            .Validate(
                options => options.InteractionLockTimeout > TimeSpan.Zero,
                "'CrestApps_Telephony:Coordination:InteractionLockTimeout' must be greater than zero.")
            .Validate(
                options => options.InteractionLockExpiration > options.InteractionLockTimeout,
                "'CrestApps_Telephony:Coordination:InteractionLockExpiration' must exceed 'InteractionLockTimeout', otherwise the reconciliation lease expires while a peer is still waiting for it and two sweeps run at once.")
            .Validate(
                options => options.NewInteractionGracePeriod > TimeSpan.Zero,
                "'CrestApps_Telephony:Coordination:NewInteractionGracePeriod' must be greater than zero, otherwise reconciliation can terminate an interaction another node has only just written.")
            .Validate(
                options => options.ClientRecordedCallMaxAge > options.NewInteractionGracePeriod,
                "'CrestApps_Telephony:Coordination:ClientRecordedCallMaxAge' must exceed 'NewInteractionGracePeriod', otherwise reconciliation can disconnect a browser-originated call that is still in progress.")
            .Validate(
                options => options.ClientRecordedCallSilenceTimeout > options.NewInteractionGracePeriod &&
                    options.ClientRecordedCallSilenceTimeout < options.ClientRecordedCallMaxAge,
                "'CrestApps_Telephony:Coordination:ClientRecordedCallSilenceTimeout' must exceed 'NewInteractionGracePeriod' and stay under 'ClientRecordedCallMaxAge', otherwise reconciliation settles a browser-originated call the soft phone is still reporting, or deletes one before it could be settled.")
            .Validate(
                options => options.TokenRefreshLockTimeout > TimeSpan.Zero,
                "'CrestApps_Telephony:Coordination:TokenRefreshLockTimeout' must be greater than zero.")
            .Validate(
                options => options.TokenRefreshLockExpiration > options.TokenRefreshLockTimeout,
                "'CrestApps_Telephony:Coordination:TokenRefreshLockExpiration' must exceed 'TokenRefreshLockTimeout', otherwise the refresh lease expires while a peer is still waiting for it and two refreshes run at once.")
            .ValidateOnStart();

        services.AddProviderIdentityResolver();
        services.AddRedaction(builder => builder.SetRedactor<ErasingRedactor>(LogDataClassifications.AddressSet));
        services.AddScoped<IVoiceIngressGate, VoiceIngressGate>();
        services.AddScoped<INormalizedVoiceEventIngestor, NormalizedVoiceEventIngestor>();
        services.AddScoped<INormalizedVoiceEventHandler, TelephonyCallHistoryVoiceEventHandler>();
        services.AddScoped<ITelephonyRemotePartyNotifier, TelephonyRemotePartyNotifier>();

        // How other modules, such as Contact Center, push to a user's soft phones without using the hub itself.
        services.AddSingleton<ISoftPhoneClientNotifier, SoftPhoneClientNotifier>();

        services.AddScoped<ITelephonyProviderResolver, DefaultTelephonyProviderResolver>();
        services.AddScoped<IVoiceAgentMediaProviderResolver, VoiceAgentMediaProviderResolver>();
        services.AddScoped<IOutboundCallScreeningService, DefaultOutboundCallScreeningService>();

        // The destination safety policy. Contact Center Voice decorates it with the approved-catalog rules; the
        // default here refuses emergency and premium destinations for every telephony consumer.
        services.TryAddScoped<IDialDestinationPolicy, DefaultDialDestinationPolicy>();

        // What an agent may transfer to. Contact Center Voice replaces this with a policy that accepts only
        // curated destinations, so the soft phone transfer field stops accepting a raw number there.
        services.TryAddScoped<ITransferTargetPolicy, DefaultTransferTargetPolicy>();

        // The line each user dials out from. Contact Center Voice replaces this with the lines assigned
        // on the tenant's phone numbers; without it every call presents the provider's default caller ID.
        services.TryAddScoped<IOutboundLineResolver, NoOutboundLineResolver>();

        // Sends each call to voicemail once, however many requests ask for it, so a caller is never greeted twice.
        services.AddScoped<ITelephonyVoicemailSendGuard, TelephonyVoicemailSendGuard>();
        services.AddScoped<ITelephonyService, DefaultTelephonyService>();
        services.AddScoped<ITelephonyCommandExecutor, DefaultTelephonyCommandExecutor>();
        services.AddScoped<IIncomingCallDispatcher, DefaultIncomingCallDispatcher>();
        services.AddTransient<IPostConfigureOptions<TelephonySettings>, TelephonySettingsConfiguration>();
        services.AddSignalOptionsChangeTokenSource<TelephonyProviderOptions>();

        services.AddScoped<ITelephonyUserAccessor, DefaultTelephonyUserAccessor>();
        services.AddScoped<ITelephonyUserTokenStore, DefaultTelephonyUserTokenStore>();
        services.AddScoped<ITelephonyAuthenticationService, DefaultTelephonyAuthenticationService>();

        services.AddScoped<ITelephonyInteractionStore, DefaultTelephonyInteractionStore>();
        services.AddScoped<ITelephonyInteractionSynchronizationService, TelephonyInteractionSynchronizationService>();
        services.AddScoped<ClientRecordedCallRecorder>();

        // Internal extension registry: the provider-neutral system of record that maps a dialed extension
        // number to an on-platform user. Providers translate the resolved user into their own live endpoint.
        services.AddScoped<ITelephonyExtensionStore, TelephonyExtensionStore>();
        services.AddScoped<ITelephonyExtensionManager, TelephonyExtensionManager>();
        services.AddScoped<ICatalogEntryHandler<TelephonyExtension>, TelephonyExtensionHandler>();
        // Extensions name the person they ring as the site names its users (see TelephonyExtensionNames).
        services.AddScoped<ITelephonyUserDisplayNames, TelephonyUserDisplayNames>();
        services.AddScoped<ITelephonyExtensionResolver, DisplayNameTelephonyExtensionResolver>();
        services.AddScoped<ITelephonyExtensionDirectory, TelephonyExtensionDirectory>();
        services.AddIndexProvider<TelephonyExtensionIndexProvider>();
        services.AddDataMigration<TelephonyExtensionIndexMigrations>();
        services.AddDisplayDriver<TelephonyExtension, TelephonyExtensionDisplayDriver>();
        services.AddNavigationProvider<TelephonyExtensionsAdminMenu>();
        // Callers wait on these jobs, so they go on two minutes after the server of a run stopped.
        services.AddFastJobRecovery();
        services.AddJob<TelephonyInteractionReconciliationJob>(TelephonyInteractionReconciliationJob.Name, TelephonyInteractionReconciliationJob.Describe)
            .ReplaceBackgroundTask(TelephonyInteractionReconciliationJob.Name, "CrestApps.OrchardCore.Telephony.BackgroundTasks.TelephonyInteractionReconciliationBackgroundTask");
        services.AddIndexProvider<TelephonyInteractionIndexProvider>();
        services.AddIndexProvider<TelephonyUserConnectionIndexProvider>();
        services.AddDataMigration<TelephonyInteractionMigrations>();
        services.AddDataMigration<TelephonyUserConnectionIndexMigrations>();
        services.AddDataMigration<TelephonyCostSettingsMigrations>();

        // The default recording media store keeps encrypted recordings under a tenant-scoped application-data
        // folder, so recordings ingested by any voice provider are namespaced per tenant and never observable
        // across tenants. The abstraction is pluggable, so a deployment can replace this with a cloud-backed
        // store without touching ingest callers.
        services.AddSingleton<IRecordingMediaStore>(serviceProvider =>
        {
            var shellOptions = serviceProvider.GetRequiredService<IOptions<ShellOptions>>().Value;
            var shellSettings = serviceProvider.GetRequiredService<ShellSettings>();
            var logger = serviceProvider.GetRequiredService<ILogger<FileSystemStore>>();
            var dataProtectionProvider = serviceProvider.GetRequiredService<IDataProtectionProvider>();
            var path = Path.Combine(
                shellOptions.ShellsApplicationDataPath,
                shellOptions.ShellsContainerName,
                shellSettings.Name,
                TelephonyConstants.RecordingMediaFolderName);
            var fileStore = new FileSystemStore(path, logger);

            return new LocalEncryptedRecordingMediaStore(fileStore, dataProtectionProvider);
        });
        services.AddScoped<IModularTenantEvents, RecordingMediaTenantEvents>();

        services
            .AddPermissionProvider<TelephonyPermissionProvider>()
            .AddResourceConfiguration<ResourceManagementOptionsConfiguration>()
            .AddSiteDisplayDriver<TelephonySettingsDisplayDriver>()
            .AddSiteDisplayDriver<TelephonyCostSettingsDisplayDriver>()
            .AddNavigationProvider<TelephonyAdminMenu>();
        services.AddSiteSettingsPermission(TelephonyConstants.SettingsGroupId, TelephonyPermissions.ManageTelephonySettings);
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        // The OAuth connect/callback/disconnect endpoints are attribute-routed on TelephonyOAuthController
        // (their named routes are preserved), so only the SignalR hub is mapped here.
        routes.MapHub<TelephonyHub>(SignalRHubRoutes.GetHubPath<TelephonyHub>());
    }
}

/// <summary>
/// Registers the shared soft phone client. This feature is enabled by dependency only; the soft phone widget
/// and the browser-extension endpoint both depend on it and reuse the presenter and resources it provides.
/// </summary>
[Feature(TelephonyConstants.Feature.SoftPhoneCore)]
public sealed class SoftPhoneCoreStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ISoftPhoneWidgetPresenter, SoftPhoneWidgetPresenter>();

        // Loads the phone-field dialer "call" button on demand, only where a phone field renders (see the provider).
        services.AddShapeTableProvider<PhoneFieldDialerShapeTableProvider>();
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        // The phone-field "call" button posts here to start a call on the caller's own soft phone, wherever it is
        // connected. It belongs to the soft phone core so it is available in both the widget and extension surfaces.
        routes.AddSoftPhoneDialerEndpoints();
    }
}

/// <summary>
/// Registers the soft phone widget feature: the admin auto-injected floating phone and the placeable
/// front-end Soft Phone widget.
/// </summary>
[Feature(TelephonyConstants.Feature.SoftPhone)]
public sealed class SoftPhoneWidgetStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddSiteDisplayDriver<SoftPhoneWidgetSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(TelephonyConstants.SettingsGroupId, TelephonyPermissions.ManageTelephonySettings);

        services
            .AddContentPart<SoftPhonePart>()
            .UseDisplayDriver<SoftPhonePartDisplayDriver>();

        services.Configure<MvcOptions>(options =>
        {
            options.Filters.Add<SoftPhoneWidgetFilter>();
        });
    }
}

/// <summary>
/// Registers the soft phone browser-extension feature: the standalone <c>/softphone</c> page and its
/// configuration endpoint hosted by the CrestApps Soft Phone browser extension.
/// </summary>
[Feature(TelephonyConstants.Feature.SoftPhoneExtension)]
public sealed class SoftPhoneExtensionStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        // The browser-extension soft phone has no in-page widget filter, so signal soft-phone presence here too;
        // otherwise the phone-field dialer "call" button (gated on that flag) never renders when the extension is
        // the only soft phone surface.
        services.Configure<MvcOptions>(options =>
        {
            options.Filters.Add<SoftPhoneExtensionDialerFilter>();
        });
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes.AddSoftPhoneExtensionEndpoints();
    }
}

[RequireFeatures(OrchardCoreFeatureIds.Contents)]
public sealed class ContentsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        // The Soft Phone widget content type lets an operator place the floating phone on the front end
        // through Design > Widgets, instead of it being auto-injected there.
        services.AddDataMigration<SoftPhoneWidgetMigrations>();
    }
}
