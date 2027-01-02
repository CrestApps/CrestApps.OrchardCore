using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Handlers;
using CrestApps.OrchardCore.ContactCenter.Indexes;
using CrestApps.OrchardCore.ContactCenter.Jobs;
using CrestApps.OrchardCore.ContactCenter.Workflows.Models;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Core.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Webhooks;
using CrestApps.OrchardCore.Webhooks.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using OrchardCore.Data.Migration;
using OrchardCore.Environment.Extensions.Features;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Models;
using OrchardCore.Jobs;
using OrchardCore.Workflows.Services;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.ContactCenter.FeatureActivationTests;

public sealed class ContactCenterFeatureActivationHost : IAsyncDisposable
{
    private readonly OrchardTestHost _host;
    private readonly IShellHost _shellHost;

    private ContactCenterFeatureActivationHost(OrchardTestHost host)
    {
        _host = host;
        _shellHost = host.ShellHost;
    }

    /// <summary>
    /// Gets the base address the test host is listening on, so a test can exercise a mapped route over real
    /// HTTP including the tenant request URL prefix.
    /// </summary>
    public Uri BaseAddress => _host.BaseAddress;

    /// <summary>
    /// Starts a real Orchard Core host that the tests create tenants inside.
    /// </summary>
    /// <param name="environmentName">
    /// The hosting environment the host reports. Defaults to development. Pass <see cref="Environments.Production"/>
    /// to exercise the guards that only refuse a value outside development.
    /// </param>
    /// <param name="shellConfiguration">
    /// Configuration entries applied to every tenant's shell configuration, keyed without the <c>OrchardCore:</c>
    /// prefix, so a test can supply the deployment configuration an operator would write.
    /// </param>
    /// <returns>The started host.</returns>
    public static async Task<ContactCenterFeatureActivationHost> StartAsync(
        string environmentName = null,
        IReadOnlyDictionary<string, string> shellConfiguration = null)
    {
        var options = new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(ContactCenterFeatureActivationHost).Assembly,
            Name = "contact-center",
            EnvironmentName = environmentName ?? Environments.Development,
            ConfigureServices = services => services.AddContactCenterProcessLiveness(),

            // Mirrors src/Startup/CrestApps.OrchardCore.Cms.Web/Program.cs: process liveness is installed ahead of
            // the Orchard Core pipeline so it answers regardless of tenant state or request URL prefix.
            ConfigurePipeline = application => application.UseContactCenterProcessLiveness(),
        };

        foreach (var entry in shellConfiguration ?? new Dictionary<string, string>())
        {
            options.Configuration[$"OrchardCore:{entry.Key}"] = entry.Value;
        }

        return new ContactCenterFeatureActivationHost(await OrchardTestHost.StartAsync(options));
    }

    public async Task<ContactCenterTenant> CreateTenantAsync(ContactCenterTenantProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var tenantName = $"cc{Guid.NewGuid():N}";

        await _host.AddTenantAsync(tenantName, tenantName);
        await _host.SetupTenantAsync(tenantName, OrchardTestHost.BlankRecipe, [.. profile.Features]);

        var settings = _host.GetSettings(tenantName);

        return new ContactCenterTenant(settings, profile);
    }

    /// <summary>
    /// Executes the supplied action inside the specified tenant's shell scope.
    /// </summary>
    /// <param name="tenant">The tenant whose shell scope should be used.</param>
    /// <param name="action">The action to execute with the tenant service provider.</param>
    public async Task ExecuteInTenantScopeAsync(
        ContactCenterTenant tenant,
        Func<IServiceProvider, Task> action)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentNullException.ThrowIfNull(action);

        await using var scope = await _shellHost.GetScopeAsync(tenant.Settings);
        await scope.UsingAsync(shellScope => action(shellScope.ServiceProvider));
    }

    /// <summary>
    /// Executes the supplied function inside the specified tenant's shell scope.
    /// </summary>
    /// <typeparam name="T">The value returned by the tenant-scoped operation.</typeparam>
    /// <param name="tenant">The tenant whose shell scope should be used.</param>
    /// <param name="action">The function to execute with the tenant service provider.</param>
    /// <returns>The value returned by <paramref name="action"/>.</returns>
    public async Task<T> ExecuteInTenantScopeAsync<T>(
        ContactCenterTenant tenant,
        Func<IServiceProvider, Task<T>> action)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentNullException.ThrowIfNull(action);

        await using var scope = await _shellHost.GetScopeAsync(tenant.Settings);
        var result = default(T);
        await scope.UsingAsync(async shellScope =>
        {
            result = await action(shellScope.ServiceProvider);
        });

        return result;
    }

    /// <summary>
    /// Forces the tenant's shell to activate, which is what the first request to that tenant does. Activation
    /// is where <see cref="OrchardCore.Modules.IModularTenantEvents.ActivatingAsync"/> runs, so a guard that
    /// refuses a configuration surfaces here rather than during setup.
    /// </summary>
    /// <param name="tenant">The tenant to activate.</param>
    public Task ActivateTenantAsync(ContactCenterTenant tenant)
    {
        ArgumentNullException.ThrowIfNull(tenant);

        return ExecuteInTenantScopeAsync(tenant, _ => Task.CompletedTask);
    }

    public async Task AssertTenantAsync(ContactCenterTenant tenant)
    {
        ArgumentNullException.ThrowIfNull(tenant);

        await using var scope = await _shellHost.GetScopeAsync(tenant.Settings);
        await scope.UsingAsync(async shellScope =>
        {
            var services = shellScope.ServiceProvider;
            var featureManager = services.GetRequiredService<IShellFeaturesManager>();
            var availableFeatures = await featureManager.GetAvailableFeaturesAsync();
            var enabledFeatures = await featureManager.GetEnabledFeaturesAsync();
            var expectedFeatures = GetDependencyClosure(availableFeatures, tenant.Profile.Features);
            var enabledFeatureIds = enabledFeatures.Select(feature => feature.Id).ToHashSet(StringComparer.Ordinal);
            var expectedCrestAppsFeatures = expectedFeatures
                .Where(IsCrestAppsFeature)
                .Order(StringComparer.Ordinal)
                .ToArray();
            var enabledCrestAppsFeatures = enabledFeatureIds
                .Where(IsCrestAppsFeature)
                .Where(featureId => !featureId.StartsWith(
                    typeof(ContactCenterFeatureActivationHost).Assembly.GetName().Name ?? string.Empty,
                    StringComparison.Ordinal))
                .Order(StringComparer.Ordinal)
                .ToArray();

            Assert.All(expectedFeatures, featureId => Assert.Contains(featureId, enabledFeatureIds));
            Assert.Equal(expectedCrestAppsFeatures, enabledCrestAppsFeatures);
            Assert.NotNull(services.GetRequiredService<IAgentPresenceManager>());
            Assert.NotNull(services.GetRequiredService<IAgentAvailabilityService>());
            Assert.NotNull(services.GetRequiredService<IAgentAvailabilityRecoveryService>());
            Assert.NotNull(services.GetRequiredService<IActivityQueueService>());
            Assert.NotNull(services.GetRequiredService<IActivityRoutingService>());
            Assert.NotNull(services.GetRequiredService<IInteractionManager>());
            Assert.NotNull(services.GetRequiredService<IProviderIdentityResolver>());
            Assert.NotNull(services.GetRequiredService<IContactCenterEventDeduplicationService>());
            Assert.Equal(typeof(AgentAvailabilityRecoveryJob), services.GetRequiredService<IOptions<JobOptions>>().Value.Find(AgentAvailabilityRecoveryJob.Name)?.JobType);
            Assert.Equal(typeof(OutboxDispatchJob), services.GetRequiredService<IOptions<JobOptions>>().Value.Find(OutboxDispatchJob.Name)?.JobType);
            Assert.Single(services.GetServices<IIndexProvider>().OfType<ContactCenterProcessedEventIndexProvider>());
            Assert.Single(
                services.GetServices<IDataMigration>(),
                migration => migration.GetType().Name == "ContactCenterProcessedEventIndexMigrations");

            var voiceProviders = services.GetServices<IContactCenterVoiceProvider>();
            var provider = Assert.Single(voiceProviders);
            var expectedProviderName = GetExpectedProviderName(tenant.Profile);
            Assert.Equal(expectedProviderName, provider.TechnicalName);
            Assert.Contains(
                services.GetServices<IProviderIdentityProvider>().SelectMany(provider => provider.GetIdentities()),
                identity => identity.CanonicalName == expectedProviderName);
            Assert.Empty(services.GetServices<IContactCenterVoiceMediaProvider>());
            Assert.Null(services.GetService<IContactCenterVoiceMediaProviderResolver>());
            var webhookHandlers = services.GetServices<IProviderWebhookInboxHandler>().ToArray();
            Assert.All(
                webhookHandlers,
                handler => Assert.NotEqual(WebhookHandlerReplaySafety.Unspecified, handler.ReplaySafety));

            Assert.Equal(typeof(ProviderWebhookInboxJob), services.GetRequiredService<IOptions<JobOptions>>().Value.Find(ProviderWebhookInboxJob.Name)?.JobType);
        });
    }

    public async Task AssertVoiceFeatureAsync(ContactCenterTenant tenant)
    {
        ArgumentNullException.ThrowIfNull(tenant);

        await using var scope = await _shellHost.GetScopeAsync(tenant.Settings);
        await scope.UsingAsync(shellScope =>
        {
            var services = shellScope.ServiceProvider;

            Assert.NotNull(services.GetRequiredService<IProviderCommandManager>());
            Assert.NotNull(services.GetRequiredService<IProviderCommandStateService>());
            Assert.NotNull(services.GetRequiredService<IProviderCommandProcessor>());
            Assert.NotNull(services.GetRequiredService<ITelephonyCommandExecutor>());
            var commandExecutors = services.GetServices<IProviderCommandTypeExecutor>().ToArray();
            Assert.Single(commandExecutors, executor => executor.CommandType == ProviderCommandType.Dial);
            Assert.Single(commandExecutors, executor => executor.CommandType == ProviderCommandType.Answer);
            Assert.Single(commandExecutors, executor => executor.CommandType == ProviderCommandType.Reject);
            Assert.Single(commandExecutors, executor => executor.CommandType == ProviderCommandType.SendToVoicemail);
            Assert.NotNull(services.GetRequiredService<IProviderVoiceEventService>());
            Assert.NotNull(services.GetRequiredService<IProviderWebhookInbox>());
            Assert.Equal(typeof(ProviderCommandRecoveryJob), services.GetRequiredService<IOptions<JobOptions>>().Value.Find(ProviderCommandRecoveryJob.Name)?.JobType);
            Assert.Single(services.GetServices<IIndexProvider>().OfType<ProviderCommandIndexProvider>());
            Assert.Single(
                services.GetServices<IDataMigration>(),
                migration => migration.GetType().Name == "ProviderCommandIndexMigrations");

            return Task.CompletedTask;
        });
    }

    public async Task AssertRecordingFeatureAsync(ContactCenterTenant tenant)
    {
        ArgumentNullException.ThrowIfNull(tenant);

        await using var scope = await _shellHost.GetScopeAsync(tenant.Settings);
        await scope.UsingAsync(shellScope =>
        {
            var services = shellScope.ServiceProvider;

            Assert.NotNull(services.GetRequiredService<IContactCenterRecordingService>());
            Assert.NotNull(services.GetRequiredService<ITelephonyCommandExecutor>());

            return Task.CompletedTask;
        });
    }

    public async Task AssertWorkflowsFeatureAsync(ContactCenterTenant tenant)
    {
        ArgumentNullException.ThrowIfNull(tenant);

        await using var scope = await _shellHost.GetScopeAsync(tenant.Settings);
        await scope.UsingAsync(shellScope =>
        {
            var services = shellScope.ServiceProvider;

            Assert.NotNull(services.GetRequiredService<IContactCenterEventDeduplicationService>());
            Assert.Single(services.GetServices<IContactCenterEventHandler>().OfType<ContactCenterWorkflowEventHandler>());
            Assert.Single(services.GetServices<IIndexProvider>().OfType<ContactCenterProcessedEventIndexProvider>());
            Assert.Single(
                services.GetServices<IDataMigration>(),
                migration => migration.GetType().Name == "ContactCenterProcessedEventIndexMigrations");

            // Every workflow trigger, the one Orchard Core raises at sign-in included, builds the activity library,
            // which creates every registered activity. One activity needing a service from a feature that is off
            // fails them all, so each one must be constructible from what this feature set registers.
            var activityNames = services.GetRequiredService<IActivityLibrary>()
                .ListActivities()
                .Select(activity => activity.Name)
                .ToArray();
            Assert.Contains(nameof(ContactCenterEvent), activityNames);
            Assert.Contains(nameof(AICallActionTask), activityNames);
            Assert.Contains(nameof(TransferAICallTask), activityNames);

            return Task.CompletedTask;
        });
    }

    public async Task DisableAndReenableProviderAsync(ContactCenterTenant tenant)
    {
        ArgumentNullException.ThrowIfNull(tenant);

        var providerFeature = GetProviderFeature(tenant.Profile);
        await UpdateFeatureAsync(tenant, providerFeature, enable: false);
        await using (var disabledScope = await _shellHost.GetScopeAsync(tenant.Settings))
        {
            await disabledScope.UsingAsync(shellScope =>
            {
                Assert.Empty(shellScope.ServiceProvider.GetServices<IContactCenterVoiceProvider>());

                return Task.CompletedTask;
            });
        }

        await UpdateFeatureAsync(tenant, providerFeature, enable: true);
        await AssertTenantAsync(tenant);
    }

    public ValueTask DisposeAsync()
        => _host.DisposeAsync();

    private async Task UpdateFeatureAsync(
        ContactCenterTenant tenant,
        string featureId,
        bool enable)
    {
        await using var scope = await _shellHost.GetScopeAsync(tenant.Settings);
        await scope.UsingAsync(async shellScope =>
        {
            var featureManager = shellScope.ServiceProvider.GetRequiredService<IShellFeaturesManager>();
            var availableFeatures = await featureManager.GetAvailableFeaturesAsync();
            var feature = availableFeatures.Single(candidate => candidate.Id == featureId);

            if (enable)
            {
                await featureManager.EnableFeaturesAsync([feature], force: true);
            }
            else
            {
                await featureManager.DisableFeaturesAsync([feature], force: false);
            }
        });
    }

    private static HashSet<string> GetDependencyClosure(
        IEnumerable<IFeatureInfo> availableFeatures,
        IEnumerable<string> seedFeatures)
    {
        var featuresById = availableFeatures.ToDictionary(feature => feature.Id, StringComparer.Ordinal);
        var closure = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>(seedFeatures);

        while (pending.TryPop(out var featureId))
        {
            if (!closure.Add(featureId))
            {
                continue;
            }

            Assert.True(featuresById.TryGetValue(featureId, out var feature), $"Feature '{featureId}' is not available.");

            foreach (var dependency in feature.Dependencies)
            {
                pending.Push(dependency);
            }
        }

        return closure;
    }

    private static string GetProviderFeature(ContactCenterTenantProfile profile)
    {
        // The provider's Contact Center voice adapter is no longer a dedicated feature: it is integration glue
        // gated on the provider module and Contact Center Voice. Toggling the provider module feature therefore
        // activates and deactivates the voice-provider registration, so that is the feature the disable/re-enable
        // round trip exercises.
        return GetExpectedProviderName(profile) switch
        {
            "Asterisk" => "CrestApps.OrchardCore.Asterisk",
            var providerName => throw new InvalidOperationException($"No provider feature is known for '{providerName}'."),
        };
    }

    private static string GetExpectedProviderName(ContactCenterTenantProfile profile)
    {
        return profile.ProviderProfile.StartsWith("asterisk-", StringComparison.Ordinal)
            ? "Asterisk"
            : throw new InvalidOperationException($"Tenant profile '{profile.Id}' uses an unknown provider profile '{profile.ProviderProfile}'.");
    }

    private static bool IsCrestAppsFeature(string featureId)
    {
        return featureId.StartsWith("CrestApps.", StringComparison.Ordinal);
    }
}
