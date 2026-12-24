using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Connections;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Markdown;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Services;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Handlers;
using CrestApps.Core.Infrastructure.Indexing;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core.AccessChanges;
using CrestApps.OrchardCore.AI.Core.Handlers;
using CrestApps.Core.AI.Realtime;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.Core.Security;
using Fluid;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Data;
using OrchardCore.Environment.Shell.Configuration;

namespace CrestApps.OrchardCore.AI.Core;

/// <summary>
/// Provides extension methods for service collection.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Protects the secrets that a recipe, a deployment import or an API call brings for a record type, with the purposes
    /// of <see cref="ImportedSecretOptions{T}"/>. Call it before the handlers that copy the data onto the record are
    /// registered, the ones CrestApps.Core adds included, because handlers run in the order they are registered.
    /// </summary>
    /// <typeparam name="T">The record type.</typeparam>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddImportedSecretProtection<T>(this IServiceCollection services)
        where T : ExtensibleEntity
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<T>, ImportedSecretProtectionHandler<T>>());

        return services;
    }

    /// <summary>
    /// Adds the AI core services.
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddAICoreServices(this IServiceCollection services)
    {
        services.AddCrestAppsCore(crestApps => crestApps
            .AddAISuite(ai => ai
                .AddMarkdown()
            )
        );

        // In Orchard Core's multi-tenant architecture, IConfiguration resolves to the
        // host configuration (project-root appsettings.json), not the tenant's ShellConfiguration
        // (which includes App_Data/appsettings.json and per-tenant overrides). The core
        // CrestApps.Core.AI library registers services that read AI settings from IConfiguration,
        // so they never see the tenant's config. Replace them with factory-based registrations
        // that provide IShellConfiguration (the tenant configuration) instead.
        services.ReplaceConfigurationServices();

        // The gate tells an API key, a host key or an OpenID application from a signed-in person before it decides.
        services.Replace(ServiceDescriptor.Scoped<IAIToolAccessGate, OrchardCoreAIToolAccessGate>());

        // Tools ask, or don't ask, the person in the chat as AIToolApprovalOptions says, wherever the tools are read.
        DecorateToolRegistry(services);

        // A chat page may stay open for days, so whether its user's sign-in still stands is read again on each turn and call.
        services.AddScoped<IAIUserSignInCheck, AIUserSignInCheck>();

        // The tool audit reads its options, such as LogArgumentValues, from the tenant's configuration.
        services.AddTransient<IConfigureOptions<AIToolAuditOptions>, AIToolAuditOptionsConfiguration>();

        // Every change to who may use a tool goes to CrestApps.Core's sink, where Core records the MCP tools accepted and
        // revoked too: to the log, and to the Audit Trail while it is on.
        services.TryAddSingleton<IAIToolAccessChangeSink, LoggingAIToolAccessChangeSink>();

        // Work without a person (post-session tasks, workflow AI tasks, the MCP and A2A settings keys) acts as the role
        // its settings name, with exactly that role's permissions, or as a visitor.
        services.Replace(ServiceDescriptor.Scoped<IAIServiceIdentityProvider, OrchardCoreAIServiceIdentityProvider>());
        services
            .AddScoped<AIServiceIdentityRoles>()
            .AddScoped<AIServiceIdentityWorkSnapshots>()
            .AddScoped<AIServiceIdentityRecordLock>()
            .AddScoped<IAIProfileCapabilityAccessCheck, AIServiceIdentityProfileAccessCheck>()
            .AddScoped<IAIProfileCapabilityAccessCheck, AIServiceIdentityWorkflowProfileAccessCheck>()
            .AddScoped<IAIProfileCapabilityAccessCheck, AIAgentAccessProfileAccessCheck>()
            .AddScoped<IAIProfileCapabilityAccessCheck, AIToolApprovalProfileAccessCheck>()
            .AddScoped<IAIServiceIdentityRoleSource, AIProfilePostSessionRoleSource>()
            .AddScoped<ICatalogEntryHandler<AIProfile>, StoredAccessRuleHandler<AIProfile, AIAgentAccessMetadata>>()
            .AddScoped<ICatalogEntryHandler<AIToolInstance>, StoredAccessRuleHandler<AIToolInstance, AIToolInstanceAccessMetadata>>()
            .AddScoped<ICatalogEntryHandler<AIProfile>, AIProfileLiquidHandler>()
            .AddScoped<ICatalogEntryHandler<AIProfile>, AIServiceIdentityProfileHandler>()
            .AddScoped<ICatalogEntryHandler<AIProfile>, AIProfileAccessChangeHandler>()
            .AddScoped<ICatalogEntryHandler<AIToolInstance>, AIToolInstanceAccessChangeHandler>()
            .AddScoped<AIToolAccessChangeRecorder>()
            .AddScoped<IAuthorizationHandler, AIServiceIdentityPermissionHandler>();

        // Settings editors keep their access changes until the action has run, so a form that is not saved records none.
        services.Configure<MvcOptions>(options => options.Filters.Add<AIToolAccessChangeFlushFilter>());

        // Checked for a tool, an agent or a profile, which also have a permission of their own.
        services.Configure<AIServiceIdentityOptions>(options =>
        {
            options.RecordPermissions[AIPermissions.AccessAITool.Name] = AIToolAuthorizationHandler.GetOwnPermission;
            options.RecordPermissions[AIPermissions.AccessAIAgent.Name] = AIAgentAuthorizationHandler.GetOwnPermission;
            options.RecordPermissions[AIPermissions.QueryAnyAIProfile.Name] = AIProfileAuthorizationHandler.GetOwnPermission;
        });

        // Permission names an access rule of a tool instance, a connection, an agent, a prompt or a resource names,
        // and each record's default permission (AccessAITool_{name}, AccessMcpConnection_{id}...), are Orchard
        // Core permissions. CrestApps.Core's resolver reads them as policy names, which Orchard Core does not have.
        services.Replace(ServiceDescriptor.Scoped<IAIToolPermissionResolver, OrchardCoreAIToolPermissionResolver>());

        // The credentials CrestApps.Core reads itself can be kept in the Orchard Core Secrets module.
        services.Replace(ServiceDescriptor.Scoped<ICredentialReader, SecretCredentialReader>());

        services
            .AddCatalogManagers()
            .AddScoped<ISearchIndexProfileStore, OrchardCoreSearchIndexProfileStore>()
            .AddScoped<DefaultSpeechVoicePresenter>()
            .AddScoped<AIToolAccessRuleEditor>()
            .AddScoped<IAIProfileTextRenderer, AIProfileTextRenderer>()
            .AddScoped<TextToSpeechVoiceSelector>()
            .AddScoped<AIModelParameterViewService>();

        services
            .AddScoped<IAuthorizationHandler, AIProfileAuthorizationHandler>()
            .AddScoped<IAuthorizationHandler, AIToolAuthorizationHandler>()
            .AddScoped<IAuthorizationHandler, SignedInUserAuthorizationHandler>()
            .AddScoped<IAuthorizationHandler, AIAgentAuthorizationHandler>()
            .AddTransient<IConfigureOptions<StoreCollectionOptions>, StoreCollectionOptionsConfiguration>();

        return services;
    }

    /// <summary>
    /// Adds the AI deployment services.
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddAIDeploymentServices(this IServiceCollection services)
    {
        services
            .AddScoped<IAIDeploymentManager, SiteSettingsAIDeploymentManager>()
            .AddScoped<ICatalogEntryHandler<AIDeployment>, AIDeploymentHandler>()
            .AddScoped<ICatalogEntryHandler<AIDeployment>, CascadedRealtimeDeploymentHandler>()
            .AddScoped<ICatalogEntryHandler<AIDeployment>, AIDeploymentApiKeyHandler>()
            .AddScoped<ICatalogEntryHandler<AIDeployment>, ImportedCredentialHandler<AIDeployment>>();

        return services;
    }

    /// <summary>
    /// Adds the orchard core indexing adapters.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="providerName">The provider name.</param>
    public static IServiceCollection AddOrchardCoreIndexingAdapters(this IServiceCollection services, string providerName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerName);

        services.TryAddKeyedScoped<ISearchIndexManager, OrchardCoreSearchIndexManager>(providerName);
        services.TryAddKeyedScoped<ISearchDocumentManager, OrchardCoreSearchDocumentManager>(providerName);

        return services;
    }

    /// <summary>
    /// Points the <see cref="AIProviderConnection"/> and <see cref="AIDeployment"/> catalogs back at the
    /// multi-source stores.
    /// </summary>
    /// <remarks>
    /// The YesSql store registrations bind these catalogs straight to the document store, which only knows
    /// about rows in the database. Anything resolving a catalog rather than
    /// <see cref="IAIProviderConnectionStore"/> or <see cref="IAIDeploymentStore"/> then misses the entries
    /// that come from configuration, so a connection declared in appsettings.json never reaches the admin
    /// pickers even though the runtime resolves it fine. The multi-source stores read every source and still
    /// delegate writes to the database, so they are safe to use everywhere.
    /// Call this after the YesSql stores are registered.
    /// </remarks>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddMultiSourceAICatalogs(this IServiceCollection services)
    {
        UseMultiSourceCatalog<AIProviderConnection, IAIProviderConnectionStore>(services);
        UseMultiSourceCatalog<AIDeployment, IAIDeploymentStore>(services);

        return services;
    }

    private static void DecorateToolRegistry(IServiceCollection services)
    {
        var registry = services.LastOrDefault(descriptor => descriptor.ServiceType == typeof(IToolRegistry) && !descriptor.IsKeyedService)
            ?? throw new InvalidOperationException($"No {nameof(IToolRegistry)} is registered.");

        if (registry.ImplementationType is not { } registryType || registryType == typeof(OrchardCoreToolRegistry))
        {
            return;
        }

        services.Replace(ServiceDescriptor.Scoped<IToolRegistry>(serviceProvider => ActivatorUtilities.CreateInstance<OrchardCoreToolRegistry>(
            serviceProvider,
            (IToolRegistry)ActivatorUtilities.CreateInstance(serviceProvider, registryType))));
    }

    private static void UseMultiSourceCatalog<TModel, TStore>(IServiceCollection services)
        where TModel : INameAwareModel, ISourceAwareModel
        where TStore : class, INamedSourceCatalog<TModel>
    {
        services.RemoveAll<ICatalog<TModel>>();
        services.RemoveAll<INamedCatalog<TModel>>();
        services.RemoveAll<ISourceCatalog<TModel>>();
        services.RemoveAll<INamedSourceCatalog<TModel>>();

        services.AddScoped<ICatalog<TModel>>(sp => sp.GetRequiredService<TStore>());
        services.AddScoped<INamedCatalog<TModel>>(sp => sp.GetRequiredService<TStore>());
        services.AddScoped<ISourceCatalog<TModel>>(sp => sp.GetRequiredService<TStore>());
        services.AddScoped<INamedSourceCatalog<TModel>>(sp => sp.GetRequiredService<TStore>());
    }

    /// <summary>
    /// Replaces core CrestApps.Core.AI configuration-backed services that inject
    /// <see cref="Microsoft.Extensions.Configuration.IConfiguration"/> (host-level) with
    /// factory-based registrations that provide <see cref="IShellConfiguration"/>
    /// (tenant-level) instead, so they can read from App_Data/appsettings.json.
    /// </summary>
    private static void ReplaceConfigurationServices(this IServiceCollection services)
    {
        services.Configure<AIProviderConnectionCatalogOptions>(o =>
        {
            // Deprecated: will be removed in a future version.
            o.ProviderSections.Add("CrestApps_AI:Providers");
        });

        ReplaceService<INamedSourceCatalogSource<AIDeployment>, ConfigurationAIDeploymentSource>(
            services,
            ServiceLifetime.Scoped,
            static sp => ActivatorUtilities.CreateInstance<ConfigurationAIDeploymentSource>(
                sp,
                sp.GetRequiredService<IShellConfiguration>(),
                sp.GetRequiredService<IOptions<AIOptions>>(),
                sp.GetRequiredService<IOptions<AIDeploymentCatalogOptions>>(),
                sp.GetRequiredService<ILogger<ConfigurationAIDeploymentSource>>()));

        // Options, unlike the catalog sources below, cannot be replaced: the core registration has already
        // bound the host configuration by the time this runs. Post-configure instead, which applies after every
        // Configure regardless of the order the modules registered in.
        services.AddTransient<IPostConfigureOptions<RealtimeTransportOptions>, RealtimeTransportOptionsConfiguration>();

        ReplaceService<INamedSourceCatalogSource<AIProviderConnection>, ConfigurationAIProviderConnectionSource>(
            services,
            ServiceLifetime.Scoped,
            static sp => ActivatorUtilities.CreateInstance<ConfigurationAIProviderConnectionSource>(
                sp,
                sp.GetRequiredService<IShellConfiguration>(),
                sp.GetRequiredService<IOptions<AIProviderConnectionCatalogOptions>>(),
                sp.GetRequiredService<ILogger<ConfigurationAIProviderConnectionSource>>()));
    }

    private static void ReplaceService<TService, TImplementation>(
        IServiceCollection services,
        ServiceLifetime lifetime,
        Func<IServiceProvider, TImplementation> factory)
        where TService : class
        where TImplementation : class, TService
    {
        // The core registers these sources with TryAddEnumerable, so several features asking for the
        // AI services each get a chance to add one. Remove every host-configuration registration, not
        // just the first, or the replaced source runs alongside one that can never see the tenant.
        for (var i = services.Count - 1; i >= 0; i--)
        {
            var existing = services[i];

            if (existing.ServiceType == typeof(TService) &&
                GetImplementationType(existing) == typeof(TImplementation))
            {
                services.RemoveAt(i);
            }
        }

        // Describe the replacement through the typed factory overloads. That keeps the delegate's
        // runtime type as Func<IServiceProvider, TImplementation>, which is what TryAddEnumerable reads
        // to decide whether the pair is already registered. A Func<IServiceProvider, object> hides the
        // implementation type, and the next feature to call into the core adds the host-configuration
        // source back.
        services.Add(lifetime switch
        {
            ServiceLifetime.Singleton => ServiceDescriptor.Singleton<TService, TImplementation>(factory),
            ServiceLifetime.Transient => ServiceDescriptor.Transient<TService, TImplementation>(factory),
            _ => ServiceDescriptor.Scoped<TService, TImplementation>(factory),
        });
    }

    /// <summary>
    /// Returns the implementation type a descriptor resolves to, mirroring how
    /// <see cref="ServiceCollectionDescriptorExtensions.TryAddEnumerable(IServiceCollection, ServiceDescriptor)"/>
    /// identifies a registration.
    /// </summary>
    /// <param name="descriptor">The descriptor.</param>
    private static Type GetImplementationType(ServiceDescriptor descriptor)
    {
        if (descriptor.ImplementationType is not null)
        {
            return descriptor.ImplementationType;
        }

        if (descriptor.ImplementationInstance is not null)
        {
            return descriptor.ImplementationInstance.GetType();
        }

        if (descriptor.ImplementationFactory is not null)
        {
            var typeArguments = descriptor.ImplementationFactory.GetType().GenericTypeArguments;

            return typeArguments.Length == 2 ? typeArguments[1] : null;
        }

        return null;
    }
}
