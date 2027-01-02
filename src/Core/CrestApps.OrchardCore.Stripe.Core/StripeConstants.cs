namespace CrestApps.OrchardCore.Stripe.Core;

/// <summary>
/// Defines constants used by the Stripe integration.
/// </summary>
public static class StripeConstants
{
    /// <summary>
    /// The payment processor key used to identify Stripe within payment records.
    /// </summary>
    public const string ProcessorKey = "Stripe";

    /// <summary>
    /// The payment processor key of Stripe's test mode beside the live one: on a store that takes real cards, people who may
    /// use test payment providers pay with it, and it always uses the test keys.
    /// </summary>
    public const string TestProcessorKey = "StripeTest";

    /// <summary>
    /// The payment method for a card presented on a Stripe Terminal reader at a register.
    /// </summary>
    public const string TerminalProviderKey = "stripe-terminal";

    /// <summary>
    /// The name of the named <see cref="System.Net.Http.HttpClient"/> used for Stripe API calls.
    /// </summary>
    public const string HttpClientName = "Stripe";

    /// <summary>
    /// Defines endpoint route names used by the Stripe module.
    /// </summary>
    public static class RouteName
    {
        /// <summary>
        /// The route name for the Stripe webhook endpoint.
        /// </summary>
        public const string CreateWebhookEndpoint = "StripeWebhook";

        /// <summary>
        /// The route name for the endpoint that creates Stripe PaymentIntents.
        /// </summary>
        public const string CreatePaymentIntentEndpoint = "StripeCreatePaymentIntent";

        /// <summary>
        /// The route name for the endpoint that creates Stripe SetupIntents.
        /// </summary>
        public const string CreateSetupIntentEndpoint = "StripeCreateSetupIntent";

        /// <summary>
        /// The route name for the endpoint that creates Stripe subscriptions.
        /// </summary>
        public const string CreateSubscriptionEndpoint = "StripeCreateSubscription";

        /// <summary>
        /// The route name for the action that verifies the Stripe secret key and provisions the webhook.
        /// </summary>
        public const string Connect = "StripeConnect";

        /// <summary>
        /// The route name for the action that disconnects the configured Stripe account.
        /// </summary>
        public const string Disconnect = "StripeDisconnect";
    }

    /// <summary>
    /// Defines feature identifiers for the Stripe module.
    /// </summary>
    public static class Feature
    {
        /// <summary>
        /// The Orchard Core feature identifier for the Stripe module.
        /// </summary>
        public const string ModuleId = "CrestApps.OrchardCore.Stripe";
    }
}
