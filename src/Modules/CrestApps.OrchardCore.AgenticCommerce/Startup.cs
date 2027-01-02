using CrestApps.OrchardCore.Core.Throttling;
using OrchardCore.RateLimits;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AgenticCommerce.Core;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.AgenticCommerce.Deployments;
using CrestApps.OrchardCore.AgenticCommerce.Drivers;
using CrestApps.OrchardCore.AgenticCommerce.Handlers;
using CrestApps.OrchardCore.AgenticCommerce.Indexes;
using CrestApps.OrchardCore.AgenticCommerce.Jobs;
using CrestApps.OrchardCore.AgenticCommerce.Migrations;
using CrestApps.OrchardCore.AgenticCommerce.Navigation;
using CrestApps.OrchardCore.AgenticCommerce.Payments;
using CrestApps.OrchardCore.AgenticCommerce.Recipes;
using CrestApps.OrchardCore.AgenticCommerce.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.SigningKeys;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using OrchardCore.Settings.Deployment;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.AgenticCommerce;

/// <summary>
/// Registers agent platforms, the store's signing keys and the protocol-neutral agent checkout.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<global::CrestApps.OrchardCore.AgenticCommerce.Core.Security.AgentSignatureReplayGuard>();
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(AgenticCommerceStorage.CollectionName));

        services
            .AddScoped<IAgentPlatformStore, AgentPlatformStore>()
            .AddScoped<IAgentPlatformManager, AgentPlatformManager>()
            .AddScoped<ICatalogManager<AgentPlatform>>(serviceProvider => serviceProvider.GetRequiredService<IAgentPlatformManager>())
            .AddScoped<ICatalogEntryHandler<AgentPlatform>, AgentPlatformHandler>()
            .AddScoped<IAgentCheckoutStore, AgentCheckoutStore>()
            .AddScoped<IAgentCheckoutService, AgentCheckoutService>()
            .AddScoped<AgentCheckoutSteps>()
            .AddScoped<IAgentItemResolver, ProductAgentItemResolver>()
            .AddScoped<IMerchantSigningKeyService, MerchantSigningKeyService>()
            .AddScoped<ISigningKeyImportSource, MerchantSigningKeyImportSource>()
            .AddScoped<AgentSiteUrls>();

        services
            .AddIndexProvider<AgentPlatformIndexProvider>()
            .AddIndexProvider<AgentCheckoutIndexProvider>()
            .AddDataMigration<AgenticCommerceMigrations>()
            .AddResumableStep<AgentPlatformHostsStep>()
            .AddResumableStep<AgentCheckoutOriginsStep>();

        services.AddDisplayDriver<AgentPlatform, AgentPlatformDisplayDriver>();
        services.AddPermissionProvider<AgenticCommercePermissionProvider>();
        services.AddSiteDisplayDriver<AgenticCommerceSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(AgenticCommerceSettingsDisplayDriver.GroupId, AgenticCommercePermissions.ManageAgenticCommerceSettings);
        services.AddNavigationProvider<AgenticCommerceAdminMenu>();

        services.AddJob<AgentCheckoutExpiryJob>(AgentCheckoutExpiryJob.Name, AgentCheckoutExpiryJob.Describe)
            .ReplaceBackgroundTask(AgentCheckoutExpiryJob.Name, "CrestApps.OrchardCore.AgenticCommerce.BackgroundTasks.AgentCheckoutExpiryBackgroundTask");
        // The store's signing keys are a key set of the shared signing keys, in Orchard Core Secrets; its rotation task
        // replaces the store's own.
        services.AddSigningKeys();
        services.AddSigningKeySet(MerchantSigningKeyService.KeySet, MerchantSigningKeyService.Configure);

        services.AddRecipeExecutionStep<AgentPlatformsStep>();

        // Always on, for the bindings whose route the agent-checkout-complete request group doesn't cover (MCP and A2A):
        // they carry completing on the route of every other operation. Tuned in CrestApps_Throttling:AttemptPolicies.
        services.AddAttemptPolicy(AgenticCommerceAttemptPolicies.CheckoutComplete, 30, TimeSpan.FromMinutes(5));
    }
}

/// <summary>
/// Agents pay with Stripe shared payment tokens and Google Pay when the Stripe module is on.
/// </summary>
[Feature(AgenticCommerceConstants.Features.AgenticCommerce)]
[RequireFeatures(StripeConstants.Feature.ModuleId)]
public sealed class StripePaymentsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IAgentPaymentHandler, StripeSharedPaymentTokenHandler>();
        services.AddScoped<IAgentPaymentHandler, GooglePayPaymentHandler>();
    }
}

/// <summary>
/// Agents pay with test credentials when the test payment provider is on.
/// </summary>
[Feature(AgenticCommerceConstants.Features.AgenticCommerce)]
[RequireFeatures(CheckoutConstants.Features.TestProvider)]
public sealed class TestPaymentsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IAgentPaymentHandler, TestAgentPaymentHandler>();
    }
}

/// <summary>
/// Agent platforms travel with recipes and deployment plans, without their credentials.
/// </summary>
[Feature(AgenticCommerceConstants.Features.AgenticCommerce)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<AgentPlatformsDeploymentSource, AgentPlatformsDeploymentStep, AgentPlatformsDeploymentStepDisplayDriver>();
        services.AddSiteSettingsPropertyDeploymentStep<AgenticCommerceSettings, DeploymentStartup>(
            S => S["Agentic commerce settings"],
            S => S["How the store sells through AI agents: checkout limits, Google Pay and 3-D Secure."]);
    }
}

/// <summary>
/// Describes the agent platforms recipe step to CrestApps Recipes.
/// </summary>
[Feature(AgenticCommerceConstants.Features.AgenticCommerce)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipeSchemasStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, AgentPlatformsRecipeStepSchema>();
        services.AddRecordsDeploymentStepSchema(nameof(AgentPlatformsDeploymentStep), "AI agent platforms", "Exports the AI agent platforms, without their credentials.");
        services.AddScoped<ISiteSettingsSchemaDefinition, AgenticCommerceSettingsSchema>();
    }
}
