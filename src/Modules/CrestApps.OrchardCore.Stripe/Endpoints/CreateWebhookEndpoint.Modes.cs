using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Core.Telemetry;
using Microsoft.Extensions.Logging;
using Stripe;

namespace CrestApps.OrchardCore.Stripe.Endpoints;

// The live and the test webhook of one Stripe account call the same address, so an event is checked against the secret of the
// mode it is from.
public static partial class CreateWebhookEndpoint
{
    /// <summary>
    /// Dispatches an event of the mode the site charges in.
    /// </summary>
    /// <param name="stripeEvent">The verified event.</param>
    /// <param name="paymentEvents">The payment event handlers.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    internal static Task DispatchAsync(Event stripeEvent, IEnumerable<IPaymentEvent> paymentEvents, CancellationToken cancellationToken = default)
        => DispatchAsync(stripeEvent, paymentEvents, StripeConstants.ProcessorKey, cancellationToken);

    /// <summary>
    /// Gets the payment provider an event is about. On a site that charges in live mode, a test event is about a payment of
    /// the test provider beside the live one.
    /// </summary>
    /// <param name="stripeEvent">The verified event.</param>
    /// <param name="options">The options of the mode the site charges in.</param>
    internal static string GetProcessorKey(Event stripeEvent, StripeOptions options)
        => options?.IsLive == true && !stripeEvent.Livemode
            ? StripeConstants.TestProcessorKey
            : StripeConstants.ProcessorKey;

    /// <summary>
    /// Checks an event's signature with the secret of the site's mode, then, on a site that charges in live mode, with the
    /// test one.
    /// </summary>
    /// <param name="json">The body Stripe sent.</param>
    /// <param name="signature">The signature Stripe sent.</param>
    /// <param name="options">The options of the mode the site charges in.</param>
    /// <param name="getTestOptions">Gets the test options. Only called when they are needed.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The event, or why there is none.</returns>
    internal static (Event Event, string Outcome) VerifyEvent(string json, string signature, StripeOptions options, Func<StripeOptions> getTestOptions, ILogger logger)
    {
        var hasSecret = !string.IsNullOrEmpty(options.WebhookSecret);
        Event stripeEvent;
        Exception failure = null;

        if (hasSecret && TryConstruct(json, signature, options.WebhookSecret, out stripeEvent, out failure))
        {
            return (stripeEvent, null);
        }

        if (options.IsLive && getTestOptions().WebhookSecret is { Length: > 0 } testSecret)
        {
            hasSecret = true;

            if (TryConstruct(json, signature, testSecret, out stripeEvent, out failure))
            {
                if (!stripeEvent.Livemode)
                {
                    return (stripeEvent, null);
                }

                // The test secret is kept less carefully than the live one, so it never vouches for a real payment.
                logger.LogError("A Stripe event that says it is live was signed with the test webhook secret, so it was refused.");

                return (null, StripeTelemetry.WebhookInvalidSignature);
            }
        }

        if (!hasSecret)
        {
            return (null, StripeTelemetry.WebhookNotConfigured);
        }

        logger.LogError(failure, "Unable to verify or deserialize the Stripe webhook payload.");

        return (null, StripeTelemetry.WebhookInvalidSignature);
    }

    private static bool TryConstruct(string json, string signature, string secret, out Event stripeEvent, out Exception failure)
    {
        try
        {
            stripeEvent = EventUtility.ConstructEvent(json, signature, secret, throwOnApiVersionMismatch: false);
            failure = null;

            return true;
        }
        catch (Exception exception)
        {
            stripeEvent = null;
            failure = exception;

            return false;
        }
    }
}
