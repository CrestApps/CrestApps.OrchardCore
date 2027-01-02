using CrestApps.OrchardCore.Stripe.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stripe;

namespace CrestApps.OrchardCore.Stripe.Services;

/// <summary>
/// Builds what calls Stripe with the keys of one mode.
/// </summary>
internal static class StripeClientFactoryExtensions
{
    /// <summary>
    /// Builds a Stripe client with the secret key of the options.
    /// </summary>
    /// <param name="serviceProvider">The tenant's services.</param>
    /// <param name="options">The options that hold the secret key.</param>
    public static StripeClient CreateStripeClient(this IServiceProvider serviceProvider, StripeOptions options)
    {
        var httpClientFactory = serviceProvider.GetRequiredService<IHttpClientFactory>();

        // Route Stripe API calls through a named HttpClient so a delegating handler can observe
        // authentication and connectivity failures and raise the Stripe "request failed" workflow event.
        // Enable Stripe.net's built-in exponential-backoff retries for transient failures and rate
        // limiting (HTTP 409/429/5xx). This keeps bulk price synchronization resilient to Stripe's
        // per-second request limits. Stripe.net reuses the idempotency key across automatic retries,
        // so retried create calls do not produce duplicate objects.
        var httpClient = new SystemNetHttpClient(
            httpClientFactory.CreateClient(StripeConstants.HttpClientName),
            maxNetworkRetries: 3);

        return new StripeClient(options.ApiKey, httpClient: httpClient);
    }

    /// <summary>
    /// Builds the payment providers on a client with the secret key of the options, apart from the site's own ones.
    /// </summary>
    /// <param name="serviceProvider">The tenant's scoped services.</param>
    /// <param name="options">The test keys.</param>
    public static StripeTestProviders CreateStripeTestProviders(this IServiceProvider serviceProvider, StripeOptions options)
    {
        var client = serviceProvider.CreateStripeClient(options);
        var subscriptions = Create<StripeSubscriptionService>(client);

        // Shared, so the one-time and recurring obligations of one begin resolve the same Stripe customer.
        var customers = new StripeCheckoutCustomerResolver(Create<StripeCustomerService>(client));
        var payments = Create<StripeCheckoutPaymentProvider>(
            Create<StripePaymentIntentService>(client),
            Create<StripePaymentMethodService>(client),
            subscriptions,
            Create<StripeRefundService>(client),
            customers,
            Create<StripeWalletService>(client, new FixedOptionsMonitor(options)));

        return new StripeTestProviders(payments, Create<StripeRecurringPaymentProvider>(subscriptions, customers));

        T Create<T>(params object[] arguments)
            => ActivatorUtilities.CreateInstance<T>(serviceProvider, arguments);
    }

    private sealed class FixedOptionsMonitor : IOptionsMonitor<StripeOptions>
    {
        public FixedOptionsMonitor(StripeOptions options)
        {
            CurrentValue = options;
        }

        public StripeOptions CurrentValue { get; }

        public StripeOptions Get(string name)
            => CurrentValue;

        public IDisposable OnChange(Action<StripeOptions, string> listener)
            => null;
    }
}
