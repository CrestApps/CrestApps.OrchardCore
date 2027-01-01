using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Services;
using CrestApps.OrchardCore;
using CrestApps.OrchardCore.AI.Core.Handlers;
using CrestApps.OrchardCore.AI.Core.Workflows;
using CrestApps.OrchardCore.AgentSkills.Mcp.Extensions;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.AccessChanges;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Mcp.Core;
using CrestApps.OrchardCore.AI.Mcp.Deployments.Drivers;
using CrestApps.OrchardCore.AI.Mcp.Deployments.Sources;
using CrestApps.OrchardCore.AI.Mcp.Deployments.Steps;
using CrestApps.OrchardCore.AI.Mcp.Drivers;
using CrestApps.OrchardCore.AI.Mcp.Endpoints;
using CrestApps.OrchardCore.AI.Mcp.Handlers;
using CrestApps.OrchardCore.AI.Mcp.Migrations;
using CrestApps.OrchardCore.AI.Mcp.Recipes;
using CrestApps.OrchardCore.AI.Mcp.Services;
using CrestApps.OrchardCore.AI.Services;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using ModelContextProtocol.AspNetCore;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.RateLimits;
using OrchardCore.Recipes;
using OrchardCore.Recipes.Events;
using OrchardCore.Security.Permissions;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.AI.Mcp;

/// <summary>
/// Registers services and configuration for this feature.
/// </summary>
public sealed class Startup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="Startup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public Startup(IStringLocalizer<Startup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        // These run before the handler AddCoreAIMcpClient adds.
        services.AddScoped<ICatalogEntryHandler<McpConnection>, McpConnectionImportHandler>();
        services.AddScoped<ICatalogEntryHandler<McpConnection>, McpConnectionSignInHandler>();

        services
            .AddCoreAIMcpClient(includeStdIoTransport: false)
            .AddCoreAIMcpClientStoresYesSql()
            .AddDataMigration<McpConnectionClientsMigrations>()
            .AddCoreAISseMcpClientTransport()
            .AddAIEgressGuards()
            .AddDisplayDriver<AIProfile, AIProfileMcpConnectionsDisplayDriver>()
            .AddScoped<McpConnectionProfileAccessCheck>()
            .AddScoped<IAIProfileCapabilityAccessCheck>(serviceProvider => serviceProvider.GetRequiredService<McpConnectionProfileAccessCheck>())
            .AddDisplayDriver<AIProfileTemplate, AIProfileTemplateMcpConnectionsDisplayDriver>()
            .AddDisplayDriver<ChatInteraction, ChatInteractionMcpConnectionsDisplayDriver>()
            .AddNavigationProvider<McpAdminMenu>()
            .AddPermissionProvider<McpPermissionsProvider>()
            .AddPermissionProvider<McpConnectionAccessPermissionsProvider>()
            .AddScoped<ICatalogEntryHandler<McpConnection>, McpConnectionHandler>()
            .AddScoped<ICatalogEntryHandler<McpConnection>, StoredAccessRuleHandler<McpConnection, McpConnectionAccessMetadata>>()
            .AddScoped<ICatalogEntryHandler<McpConnection>, McpConnectionAccessChangeHandler>()
            .AddScoped<ICatalogEntryHandler<McpConnection>, ImportedCredentialHandler<McpConnection>>()
            .AddDisplayDriver<McpConnection, McpConnectionDisplayDriver>()
            .AddDisplayDriver<McpConnection, SseMcpConnectionDisplayDriver>()
            .AddDisplayDriver<McpConnection, McpConnectionAccessDisplayDriver>()
            .AddDisplayDriver<McpToolReviewItem, McpToolReviewItemDisplayDriver>();
    }
}

/// <summary>
/// Registers services and configuration for the StdIo feature.
/// </summary>
[Feature(McpPermissions.Feature.Stdio)]
public sealed class StdIoStartup : StartupBase
{
    private readonly ShellSettings _shellSettings;
    private readonly IShellConfiguration _shellConfiguration;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="StdIoStartup"/> class.
    /// </summary>
    /// <param name="shellSettings">The settings of the current tenant.</param>
    /// <param name="shellConfiguration">The tenant's configuration, which the host's operator controls.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public StdIoStartup(
        ShellSettings shellSettings,
        IShellConfiguration shellConfiguration,
        IStringLocalizer<StdIoStartup> stringLocalizer)
    {
        _shellSettings = shellSettings;
        _shellConfiguration = shellConfiguration;
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        // A local connection starts a process on the server, which only the host's operator may do. The feature is
        // default-tenant-only; a child tenant that enabled it before that keeps it enabled but gets no transport, so
        // it can neither create a local connection nor start one.
        if (!_shellSettings.IsDefaultShell())
        {
            return;
        }

        services.Configure<McpStdioOptions>(_shellConfiguration.GetSection(McpStdioOptions.SectionName));

        // The package's transport is replaced by one that checks the tenant and the host's allowed commands before it
        // starts anything.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IMcpClientTransportProvider, GuardedStdioClientTransportProvider>());
        services.Configure<McpClientAIOptions>(options =>
        {
            options.AddTransportType(McpConstants.TransportTypes.StdIo, entry =>
            {
                entry.DisplayName = S["Standard input/output"];
                entry.Description = S["Uses standard input/output streams to communicate with a locally running model process. Ideal for local subprocess integration."];
            });
        });

        services.AddDisplayDriver<McpConnection, StdioMcpConnectionDisplayDriver>();
    }
}

/// <summary>
/// Registers services and configuration for the Recipes feature.
/// </summary>
[Feature(AIConstants.Feature.ConnectionManagement)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<McpConnectionStep>();
    }
}

/// <summary>
/// Registers services and configuration for the OCDeployments feature.
/// </summary>
[Feature(AIConstants.Feature.ConnectionManagement)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class OCDeploymentsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<McpConnectionDeploymentSource, McpConnectionDeploymentStep, McpConnectionDeploymentStepDisplayDriver>();
    }
}

/// <summary>
/// Registers services and configuration for the McpServer feature.
/// </summary>
[Feature(McpPermissions.Feature.Server)]
public sealed class McpServerStartup : StartupBase
{
    private const string McpServerPolicyName = "McpServerPolicy";

    private readonly IShellConfiguration _shellConfiguration;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpServerStartup"/> class.
    /// </summary>
    /// <param name="shellConfiguration">The tenant's configuration.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public McpServerStartup(IShellConfiguration shellConfiguration, IStringLocalizer<McpServerStartup> stringLocalizer)
    {
        _shellConfiguration = shellConfiguration;
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAIMcpServer()
           .AddCoreAIMcpServerStoresYesSql()
           .AddDataMigration<McpConnectionServerMigrations>()
           .AddDataMigration<McpServerApiKeyMigrations>();

        services.AddOrchardCoreAgentSkillServices(_ => { });

        // Also register OC implementations under the framework interfaces
        // so the shared WithCrestAppsHandlers() can resolve them.
        services.AddTransient<IConfigureOptions<McpServerOptions>, McpServerOptionsConfiguration>();
        services.AddSignalOptionsChangeTokenSource<McpServerOptions>();
        services.AddPermissionProvider<McpServerPermissionsProvider>();

        // Register the MCP server site settings editor so operators can configure authentication and
        // opt in the tools and tool instances exposed to MCP clients.
        services.AddSiteDisplayDriver<McpServerSettingsDisplayDriver>()
            .AddSiteDisplayDriver<McpServerKeyIdentityDisplayDriver>()
            .AddSiteDisplayDriver<McpServerHostSettingsDisplayDriver>()
            .AddNavigationProvider<AISiteSettingsAdminMenu>();
        services.AddSiteSettingsPermission(AIConstants.AISettingsGroupId, McpServerPermissionsProvider.ManageMcpServerSettings);

        // A recipe may carry the API key in plain text; the site keeps only its hash.
        services.AddTransient<IRecipeEventHandler, McpServerApiKeyRecipeEvents>();

        // A recipe that changes who may use the server is recorded as the settings page records it.
        services
            .AddAIToolAccessSettingsRecipeEvents<CrestApps.OrchardCore.AI.Mcp.Models.McpServerSettings>("McpServer", "MCP server", McpServerSettingsDisplayDriver.GetAccessSettings)
            .AddAIToolAccessSettingsRecipeEvents<CrestApps.OrchardCore.AI.Mcp.Models.McpServerSettings>("McpServer", "MCP server", settings => AIToolAccessSettingsChanges.Build(("key role", AIToolAccessSnapshots.ForValue(settings.KeyRoleName))))
            .AddAIToolAccessSettingsRecipeEvents<CrestApps.OrchardCore.AI.Mcp.Models.McpServerSettings>("McpServerHost", "MCP server host", McpServerHostSettingsDisplayDriver.GetAccessSettings);

        // Register the authorization handler for MCP server.
        services.AddScoped<IAuthorizationHandler, McpServerAuthorizationHandler>();
        services.AddScoped<IAIProfileReachProvider, McpServerAIProfileReachProvider>();

        // In OpenID mode, a refused request points the client to the protected resource metadata (RFC 9728).
        // It decorates the handler registered before it, so other modules keep their own handling.
        var previousResultHandler = services.LastOrDefault(descriptor => descriptor.ServiceType == typeof(IAuthorizationMiddlewareResultHandler) && !descriptor.IsKeyedService);

        services.RemoveAll<IAuthorizationMiddlewareResultHandler>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler>(serviceProvider => new McpAuthorizationResultHandler(CreatePreviousResultHandler(serviceProvider, previousResultHandler)));

        // Register API key authentication scheme. The key kept in a secret is read once for the tenant every few seconds.
        services.AddSingleton<McpServerApiKeyCache>();
        services.AddAuthentication()
            .AddScheme<McpApiKeyAuthenticationOptions, McpApiKeyAuthenticationHandler>(
                McpApiKeyAuthenticationDefaults.AuthenticationScheme, options => { });

        // Each prompt and resource has a permission of its own, the default of its access rule.
        services.AddPermissionProvider<McpCapabilityAccessPermissionsProvider>();

        // Register MCP Prompt services.
        services.AddNavigationProvider<McpPromptsAdminMenu>()
            .AddScoped<ICatalogEntryHandler<McpPrompt>, McpPromptHandler>()
            .AddScoped<ICatalogEntryHandler<McpPrompt>, StoredAccessRuleHandler<McpPrompt, McpCapabilityAccessMetadata>>()
            .AddScoped<ICatalogEntryHandler<McpPrompt>, McpPromptAccessChangeHandler>()
            .AddDisplayDriver<McpPrompt, McpPromptDisplayDriver>()
            .AddDisplayDriver<McpPrompt, McpPromptAccessDisplayDriver>();

        // Register MCP Resource services.
        services.AddNavigationProvider<McpResourcesAdminMenu>()
            .AddScoped<ICatalogEntryHandler<McpResource>, McpResourceHandler>()
            .AddScoped<ICatalogEntryHandler<McpResource>, StoredAccessRuleHandler<McpResource, McpCapabilityAccessMetadata>>()
            .AddScoped<ICatalogEntryHandler<McpResource>, McpResourceAccessChangeHandler>()
            .AddScoped<ICatalogEntryHandler<McpResource>, ImportedCredentialHandler<McpResource>>()
            .AddDisplayDriver<McpResource, McpResourceDisplayDriver>()
            .AddDisplayDriver<McpResource, McpResourceAccessDisplayDriver>();

        // File resources read only the tenant's own folder (App_Data/Sites/{tenant}/McpFiles), never the content root.
        services.AddScoped<IMcpFileProviderResolver, DefaultMcpFileProviderResolver>();
        services.Configure<McpFileResourceOptions>(_shellConfiguration.GetSection(McpFileResourceOptions.SectionName));

        // Register built-in File resource type handler.
        services.AddCoreAIMcpResourceType<FileResourceTypeHandler>(FileResourceTypeHandler.TypeName, entry =>
        {
            entry.DisplayName = S["File"];
            entry.Description = S["Reads files from this tenant's MCP files folder (App_Data/Sites/{tenant}/McpFiles)."];
            entry.SupportedVariables =
            [
                new McpResourceVariable("providerName") { Description = S["The name of the file provider to use."] },
                new McpResourceVariable("fileName") { Description = S["The file path within the provider."] },
            ];
        });

        _ = services.AddMcpServer(options =>
        {
            options.ServerInfo = new()
            {
                Name = "Orchard Core MCP Server",
                Version = CrestAppsManifestConstants.Version,
            };
        })
        .WithHttpTransport()
        .WithCrestAppsHandlers()
        .WithShellScopes();

        // Keep sessions for initialize-handshake clients so GET and DELETE /mcp are mapped.
        services.AddTransient<IConfigureOptions<HttpServerTransportOptions>, McpHttpTransportOptionsConfiguration>();

        // Configure authorization policy.
        // The actual authorization logic is handled by McpServerAuthorizationHandler which reads the options at runtime.
        services.AddAuthorizationBuilder()
            .AddPolicy(McpServerPolicyName, policy =>
            {
                // Add all possible authentication schemes - authentication will be attempted for each.
                // The McpApiKeyAuthenticationHandler returns NoResult if API key auth is not configured,
                // allowing other schemes to be tried.
                policy.AddAuthenticationSchemes(McpApiKeyAuthenticationDefaults.AuthenticationScheme, "Api");
                policy.AddRequirements(new McpServerAuthorizationRequirement());
            });
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        // Always apply the authorization policy. The McpServerAuthorizationHandler dynamically
        // checks McpServerOptions.AuthenticationType on every request, allowing the "None" mode
        // to pass through without credentials.
        // The origin check refuses web pages from origins that are not allowed and hosts that are not listed, which
        // stops DNS rebinding.
        routes.MapMcp(McpProtectedResource.EndpointPath)
            .WaitForMcpRequests()
            .RequireMcpOriginCheck()
            .RequireAuthorization(McpServerPolicyName)
            .WithRateLimitGroup(AIConstants.RateLimitGroups.McpServer);

        routes.MapMcpProtectedResourceMetadata();
    }

    private static IAuthorizationMiddlewareResultHandler CreatePreviousResultHandler(IServiceProvider serviceProvider, ServiceDescriptor descriptor)
        => descriptor switch
        {
            null => new AuthorizationMiddlewareResultHandler(),
            { ImplementationInstance: IAuthorizationMiddlewareResultHandler instance } => instance,
            { ImplementationFactory: not null } => (IAuthorizationMiddlewareResultHandler)descriptor.ImplementationFactory(serviceProvider),
            { ImplementationType: not null } => (IAuthorizationMiddlewareResultHandler)ActivatorUtilities.CreateInstance(serviceProvider, descriptor.ImplementationType),
            _ => new AuthorizationMiddlewareResultHandler(),
        };
}

/// <summary>
/// Registers services and configuration for the McpPromptRecipes feature.
/// </summary>
[Feature(McpPermissions.Feature.Server)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class McpPromptRecipesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<McpPromptStep>();
    }
}

/// <summary>
/// Registers services and configuration for the McpPromptDeployments feature.
/// </summary>
[Feature(McpPermissions.Feature.Server)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class McpPromptDeploymentsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<McpPromptDeploymentSource, McpPromptDeploymentStep, McpPromptDeploymentStepDisplayDriver>();
    }
}

/// <summary>
/// Registers services and configuration for the McpResourceRecipes feature.
/// </summary>
[Feature(McpPermissions.Feature.Server)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class McpResourceRecipesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<McpResourceStep>();
    }
}

/// <summary>
/// Registers services and configuration for the McpResourceDeployments feature.
/// </summary>
[Feature(McpPermissions.Feature.Server)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class McpResourceDeploymentsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<McpResourceDeploymentSource, McpResourceDeploymentStep, McpResourceDeploymentStepDisplayDriver>();
    }
}

/// <summary>
/// Registers services and configuration for the McpContentResource feature.
/// </summary>
[Feature(McpPermissions.Feature.Server)]
[RequireFeatures(OrchardCoreFeatureIds.Contents)]
public sealed class McpContentResourceStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpContentResourceStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public McpContentResourceStartup(IStringLocalizer<McpContentResourceStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAIMcpResourceType<ContentByIdResourceTypeHandler>(ContentByIdResourceTypeHandler.TypeName, entry =>
        {
            entry.DisplayName = S["Content item"];
            entry.Description = S["Retrieves a specific content item the caller may view, by its ID or version ID."];
            entry.SupportedVariables =
            [
                new McpResourceVariable("contentItemId") { Description = S["The content item ID to retrieve."] },
                new McpResourceVariable("contentItemVersionId") { Description = S["The content item version ID to retrieve a specific version."] },
            ];
        });

        services.AddCoreAIMcpResourceType<ContentByTypeResourceTypeHandler>(ContentByTypeResourceTypeHandler.TypeName, entry =>
        {
            entry.DisplayName = S["Content type"];
            entry.Description = S["Lists the published content items of a given content type that the caller may view, {0} at a time.", ContentByTypeResourceTypeHandler.PageSize];
            entry.SupportedVariables =
            [
                new McpResourceVariable("contentType") { Description = S["The content type to query."] },
                new McpResourceVariable("page") { Description = S["The page to list, starting at 1. You can leave it out when the path ends with the content type: an app then adds ?page=2 to the address to read page 2."] },
            ];
        });
    }
}

/// <summary>
/// Registers services and configuration for the McpRecipeSchemaResource feature.
/// </summary>
[Feature(McpPermissions.Feature.Server)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class McpRecipeSchemaResourceStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpRecipeSchemaResourceStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public McpRecipeSchemaResourceStartup(IStringLocalizer<McpRecipeSchemaResourceStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAIMcpResourceType<RecipeSchemaResourceTypeHandler>(RecipeSchemaResourceTypeHandler.TypeName, entry =>
        {
            entry.DisplayName = S["Recipe schema"];
            entry.Description = S["Provides the full JSON schema definition for recipes including all steps."];
        });

        services.AddCoreAIMcpResourceType<RecipeStepSchemaResourceTypeHandler>(RecipeStepSchemaResourceTypeHandler.TypeName, entry =>
        {
            entry.DisplayName = S["Recipe step schema"];
            entry.Description = S["Provides the JSON schema for a specific recipe step."];
            entry.SupportedVariables =
            [
                new McpResourceVariable("stepName") { Description = S["The name of the recipe step."] },
            ];
        });

        services.AddCoreAIMcpResourceType<RecipeContentResourceTypeHandler>(RecipeContentResourceTypeHandler.TypeName, entry =>
        {
            entry.DisplayName = S["Recipe"];
            entry.Description = S["Returns the JSON content of a specific recipe by name."];
            entry.SupportedVariables =
            [
                new McpResourceVariable("recipeName") { Description = S["The name of the recipe to retrieve."] },
            ];
        });
    }
}

/// <summary>
/// Registers services and configuration for the McpMediaResource feature.
/// </summary>
[Feature(McpPermissions.Feature.Server)]
[RequireFeatures(OrchardCoreFeatureIds.Media)]
public sealed class McpMediaResourceStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpMediaResourceStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public McpMediaResourceStartup(IStringLocalizer<McpMediaResourceStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAIMcpResourceType<MediaResourceTypeHandler>(MediaResourceTypeHandler.TypeName, entry =>
        {
            entry.DisplayName = S["Media"];
            entry.Description = S["Reads files the caller may view from Orchard Core's media store."];
            entry.SupportedVariables =
            [
                new McpResourceVariable("path") { Description = S["The media path to read."] },
            ];
        });
    }
}

/// <summary>
/// Contributes the MCP connections field to the AI completion with config workflow activity.
/// </summary>
[RequireFeatures(McpPermissions.Feature.Area, "CrestApps.OrchardCore.AI.Chat.Interactions", OrchardCoreFeatureIds.Workflows)]
public sealed class ChatInteractionsWorkflowsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<AICompletionWithConfigTask, AICompletionWithConfigMcpConnectionsDisplayDriver>();
    }
}

/// <summary>
/// Holds each MCP caller to a generous number of calls a minute to the MCP server, when Orchard Core's Rate Limits feature
/// is enabled. The limiter runs before the endpoint's own authentication, so a client that sends the settings key or an
/// OpenID access token is counted by its IP address; a signed-in browser user is counted by user.
/// </summary>
[Feature(McpPermissions.Feature.Server)]
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class McpServerRateLimitsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<RateLimitsOptions>(options => options.AddClientGroupRateLimit(
            AIConstants.RateLimitGroups.McpServer,
            AIConstants.RateLimitGroups.RequestsPerMinute,
            TimeSpan.FromMinutes(1)));
    }
}
