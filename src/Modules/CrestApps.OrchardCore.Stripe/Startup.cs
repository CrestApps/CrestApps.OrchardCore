using CrestApps.OrchardCore.Hosting;
using CrestApps.OrchardCore.Core.Throttling;
using OrchardCore.RateLimits;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Customers.PersonalData;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Stripe.Api;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Deployments.Drivers;
using CrestApps.OrchardCore.Stripe.Deployments.Sources;
using CrestApps.OrchardCore.Stripe.Deployments.Steps;
using CrestApps.OrchardCore.Stripe.Drivers;
using CrestApps.OrchardCore.Stripe.Endpoints;
using CrestApps.OrchardCore.Stripe.Handlers;
using CrestApps.OrchardCore.Stripe.Indexes;
using CrestApps.OrchardCore.Stripe.Migrations;
using CrestApps.OrchardCore.Stripe.Models;
using CrestApps.OrchardCore.Stripe.Recipes;
using CrestApps.OrchardCore.Stripe.Services;
using CrestApps.OrchardCore.Stripe.Workflows;
using CrestApps.OrchardCore.Stripe.Workflows.Drivers;
using CrestApps.OrchardCore.Stripe.Workflows.Events;
using CrestApps.OrchardCore.Webhooks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.ResourceManagement;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using OrchardCore.Workflows.Helpers;
using Stripe;

namespace CrestApps.OrchardCore.Stripe;

/// <summary>
/// Configures the Stripe module services and routes.
/// </summary>
public sealed class Startup : StartupBase
{
    private readonly IShellConfiguration _shellConfiguration;

    /// <summary>
    /// Initializes a new instance of the <see cref="Startup"/> class.
    /// </summary>
    /// <param name="shellConfiguration">The tenant configuration the optional <c>CrestApps_Stripe</c> section is bound from.</param>
    public Startup(IShellConfiguration shellConfiguration)
    {
        _shellConfiguration = shellConfiguration;
    }

    /// <summary>
    /// Registers Stripe services, settings drivers, permissions, migrations, indexes, and resource options.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    public override void ConfigureServices(IServiceCollection services)
    {
        // Keys from appsettings.json, environment variables, user secrets or a secret store. Each value present here
        // wins over the one stored on the settings page; see StripeOptionsConfiguration.
        services.Configure<StripeConfigurationOptions>(_shellConfiguration.GetSection(StripeConfigurationOptions.SectionName));

        services.AddSiteDisplayDriver<StripeSettingsDisplayDriver>();
        services.AddScoped<IStoreSetupStep, StripeSetupStep>();
        services.AddTransient<IConfigureOptions<StripeOptions>, StripeOptionsConfiguration>();

        // The options are rebuilt when the Stripe settings change, so a new key is used without a tenant restart.
        services.AddSignalOptionsChangeTokenSource<StripeOptions>();
        services.AddSecretOptionsCache<StripeOptions>();
        services.AddTransient<IConfigureOptions<ResourceManagementOptions>, ResourceManagementOptionsConfiguration>();
        services.AddNavigationProvider<AdminMenu>();
        services.AddPermissionProvider<StripePermissionsProvider>();

        // Lets a role that holds only the Stripe permission open Settings > Payments > Stripe,
        // not just users who hold the global ManageSettings permission.
        services.AddSiteSettingsPermission(StripeSettingsDisplayDriver.GroupId, StripePermissions.ManageStripeSettings);

        services.AddScoped<IStripeConnectService, StripeConnectService>();
        services.AddScoped<StripeWorkflowNotifier>();
        services.AddTransient<StripeApiFailureHandler>();
        services
            .AddHttpClient(StripeConstants.HttpClientName)
            .AddHttpMessageHandler<StripeApiFailureHandler>();

        services.AddScoped<IRestoredSiteHandler, StripeRestoredSiteHandler>();
        services.AddDataMigration<StripeWebhookMigrations>();
        services.AddIndexProvider<ProcessedStripeWebhookEventIndexProvider>();
        services.AddDataMigration<StripePartyCustomerMigrations>();
        services.AddIndexProvider<StripePartyCustomerIndexProvider>();

        services.AddScoped<IStripeSubscriptionService, StripeSubscriptionService>();
        services.AddScoped<IStripePaymentIntentService, StripePaymentIntentService>();
        services.AddScoped<IStripePaymentMethodService, StripePaymentMethodService>();
        services.AddScoped<IStripeCustomerService, StripeCustomerService>();
        services.AddScoped<IStripeRefundService, StripeRefundService>();

        // Exports and redacts the Stripe customers that hold a person's contact, for access and erasure requests.
        services.AddScoped<ICommercePersonalDataContributor, StripePersonalDataContributor>();

        services.AddScoped(sp =>
        {
            var options = sp.GetRequiredService<IOptionsMonitor<StripeOptions>>();
            var httpClientFactory = sp.GetRequiredService<IHttpClientFactory>();

            // Route Stripe API calls through a named HttpClient so a delegating handler can observe
            // authentication and connectivity failures and raise the Stripe "request failed" workflow event.
            // Enable Stripe.net's built-in exponential-backoff retries for transient failures and rate
            // limiting (HTTP 409/429/5xx). This keeps bulk price synchronization resilient to Stripe's
            // per-second request limits. Stripe.net reuses the idempotency key across automatic retries,
            // so retried create calls do not produce duplicate objects.
            var httpClient = new SystemNetHttpClient(
                httpClientFactory.CreateClient(StripeConstants.HttpClientName),
                maxNetworkRetries: 3);

            // Built per scope from the current options, so a changed key is used from the next request on.
            return new StripeClient(options.CurrentValue.ApiKey, httpClient: httpClient);
        });
    }

    /// <summary>
    /// Configures the Stripe webhook endpoint route.
    /// </summary>
    /// <param name="builder">The application builder.</param>
    /// <param name="routes">The endpoint route builder.</param>
    /// <param name="serviceProvider">The application service provider.</param>
    public override void Configure(IApplicationBuilder builder, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes
            .AddWebhookEndpoint<Startup>();
    }
}

/// <summary>
/// Registers the deployment step that exports the Stripe settings.
/// </summary>
/// <remarks>
/// The settings get a step of their own rather than the standard site settings step because they hold data-protected
/// secrets: the standard step would copy the encrypted values, which no other environment can decrypt, and its import
/// replaces the stored settings whole, which would erase the destination's credentials.
/// </remarks>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <summary>
    /// Registers the Stripe settings deployment source, step and step display driver.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<StripeSettingsDeploymentSource, StripeSettingsDeploymentStep, StripeSettingsDeploymentStepDisplayDriver>();
    }
}

/// <summary>
/// Registers the recipe step that imports the Stripe settings and protects the secrets it carries.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    /// <summary>
    /// Registers the Stripe settings recipe step.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<StripeSettingsStep>();
    }
}

/// <summary>
/// Registers the generic Stripe checkout payment provider when the checkout framework is present, so any
/// checkout can collect and refund a card payment through Stripe without depending on the
/// subscription-specific Stripe endpoints.
/// </summary>
[RequireFeatures(CheckoutConstants.Features.Area)]
public sealed class CheckoutStartup : StartupBase
{
    /// <summary>
    /// Registers the Stripe checkout payment and refund provider.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    public override void ConfigureServices(IServiceCollection services)
    {
        // Scoped so the one-time and recurring obligations of one begin resolve the same Stripe customer.
        services.AddScoped<IStripeCheckoutCustomerResolver, StripeCheckoutCustomerResolver>();
        services.AddScoped<IStripeWalletService, StripeWalletService>();
        services.AddScoped<ICheckoutGatewayModeProvider, StripeGatewayModeProvider>();
        services.AddScoped<StripeCheckoutPaymentProvider>();
        services.AddScoped<ICheckoutPaymentProvider>(sp => sp.GetRequiredService<StripeCheckoutPaymentProvider>());
        services.AddScoped<ICheckoutPaymentRefundProvider>(sp => sp.GetRequiredService<StripeCheckoutPaymentProvider>());
        services.AddScoped<ICheckoutSavedPaymentMethodProvider>(sp => sp.GetRequiredService<StripeCheckoutPaymentProvider>());
        services.AddScoped<ICheckoutRecurringPaymentProvider, StripeRecurringPaymentProvider>();
        services.AddScoped<ICheckoutRecurringChangePreviewProvider, StripeRecurringPaymentProvider>();
        services.AddScoped<ICheckoutRecurringPaymentMethodProvider, StripeRecurringPaymentMethodProvider>();

        // Adds a card without a payment from a payment methods page, on Stripe's own page.
        services.AddScoped<IStripePartyCustomerStore, StripePartyCustomerStore>();
        services.AddScoped<IStripePaymentMethodSetupService, StripePaymentMethodSetupService>();
        services.AddScoped<ICheckoutPaymentMethodSetupProvider, StripePaymentMethodSetupProvider>();
        services.AddDisplayDriver<CheckoutFlowPaymentMethod, StripeCheckoutPaymentMethodDisplayDriver>();
        services.AddScoped<ICheckoutPaymentClientConfigurationProvider, StripeCheckoutClientConfigurationProvider>();
    }
}

/// <summary>
/// Registers the Stripe workflow events and the payment-event bridge that raises them, so operators can
/// react to Stripe payment lifecycle events and connection failures with custom workflows.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class StripeWorkflowsStartup : StartupBase
{
    /// <summary>
    /// Registers the Stripe workflow event activities and the payment-event to workflow-event bridge.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IPaymentEvent, StripeWorkflowPaymentEventHandler>();

        services.AddActivity<StripePaymentReceivedEvent, StripeEventActivityDisplayDriver<StripePaymentReceivedEvent>>();
        services.AddActivity<StripeSubscriptionCreatedEvent, StripeEventActivityDisplayDriver<StripeSubscriptionCreatedEvent>>();
        services.AddActivity<StripePaymentIntentSucceededEvent, StripeEventActivityDisplayDriver<StripePaymentIntentSucceededEvent>>();
        services.AddActivity<StripePaymentFailedEvent, StripeEventActivityDisplayDriver<StripePaymentFailedEvent>>();
        services.AddActivity<StripePaymentCanceledEvent, StripeEventActivityDisplayDriver<StripePaymentCanceledEvent>>();
        services.AddActivity<StripePaymentRefundedEvent, StripeEventActivityDisplayDriver<StripePaymentRefundedEvent>>();
        services.AddActivity<StripeDisputeCreatedEvent, StripeEventActivityDisplayDriver<StripeDisputeCreatedEvent>>();
        services.AddActivity<StripeRequestFailedEvent, StripeEventActivityDisplayDriver<StripeRequestFailedEvent>>();
    }
}

/// <summary>
/// The buyer's saved cards in their storefront account, when the Commerce account is there.
/// </summary>
[RequireFeatures(CheckoutConstants.Features.Area, CrestApps.OrchardCore.Commerce.CommerceConstants.Features.Foundation)]
public sealed class CommerceAccountStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddNavigationProvider<Navigation.StripeAccountMenu>();
}

/// <summary>
/// Stripe Terminal readers at the registers of the Point of Sale feature: a card presented on a reader pays a register's
/// sale, and the till app lists, pairs and, in test mode, tries readers.
/// </summary>
[RequireFeatures("CrestApps.OrchardCore.PointOfSale")]
public sealed class TerminalStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<StripeTerminalPaymentProvider>();
        services.AddScoped<ICheckoutPaymentProvider>(serviceProvider => serviceProvider.GetRequiredService<StripeTerminalPaymentProvider>());
        services.AddScoped<ICheckoutPaymentRefundProvider>(serviceProvider => serviceProvider.GetRequiredService<StripeTerminalPaymentProvider>());
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
        => routes.MapStripeTerminalApi();
}

/// <summary>
/// Processes verified Stripe events from the provider webhook inbox: the webhook endpoint stores each event and answers
/// Stripe at once, and the payment handlers run from storage with retries.
/// </summary>
[RequireFeatures(WebhooksConstants.Feature.ProviderInbox)]
public sealed class ProviderInboxStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IProviderWebhookInboxHandler, StripeWebhookInboxHandler>();
}
