using System.Net;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Core.Models;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Stripe;

namespace CrestApps.OrchardCore.Stripe.Services;

/// <summary>
/// The Stripe implementation of <see cref="ICheckoutRecurringPaymentProvider"/>. It turns a recurring
/// checkout obligation into a real Stripe subscription, and lets that agreement be canceled or changed
/// later.
/// </summary>
/// <remarks>
/// The price is defined inline rather than looked up from a pre-created Stripe price. That is what makes
/// "subscribe to any product at any price point" possible: nothing has to be synchronized to Stripe before
/// it can be sold, so per-customer, computed, and one-off amounts all work.
///
/// Every write carries the attempt's idempotency key, so a retried begin resumes the same subscription
/// instead of billing the customer a second time.
/// </remarks>
public sealed class StripeRecurringPaymentProvider : ICheckoutRecurringPaymentProvider, ICheckoutRecurringChangePreviewProvider
{
    /// <summary>
    /// The key the client script uses to hand over the tokenized payment method the agreement is created
    /// against.
    /// </summary>
    public const string PaymentMethodDataKey = "paymentMethodId";

    /// <summary>
    /// The key of the Stripe customer to charge. Only server code sets it (it is server-only provider data): the customer
    /// is otherwise resolved on the server for the checkout.
    /// </summary>
    public const string CustomerDataKey = CheckoutPaymentDataKeys.ProviderCustomerReference;

    private readonly IStripeSubscriptionService _subscriptionService;
    private readonly IStripeCheckoutCustomerResolver _customerResolver;
    private readonly ILogger _logger;
    private readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="StripeRecurringPaymentProvider"/> class.
    /// </summary>
    /// <param name="subscriptionService">The Stripe subscription service.</param>
    /// <param name="customerResolver">The resolver for the customer this checkout belongs to.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public StripeRecurringPaymentProvider(
        IStripeSubscriptionService subscriptionService,
        IStripeCheckoutCustomerResolver customerResolver,
        ILogger<StripeRecurringPaymentProvider> logger,
        IStringLocalizer<StripeRecurringPaymentProvider> stringLocalizer)
    {
        _subscriptionService = subscriptionService;
        _customerResolver = customerResolver;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public string Key => StripeConstants.ProcessorKey;

    /// <inheritdoc/>
    public async Task<PaymentBeginResult> BeginRecurringAsync(BeginRecurringPaymentContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(context.Attempt);
        ArgumentNullException.ThrowIfNull(context.Interval);

        var attempt = context.Attempt;
        var paymentMethodId = CheckoutPaymentDataKeys.GetValue(context.ProviderData, PaymentMethodDataKey);

        if (string.IsNullOrEmpty(paymentMethodId))
        {
            // Stripe cannot bill a future cycle without a reusable payment method, and only the browser can
            // produce one. Failing here beats creating a subscription that can never collect.
            return PaymentBeginResult.Failure("A payment method is required before a recurring payment can be set up.");
        }

        var interval = MapInterval(context.Interval.Type);

        if (interval is null)
        {
            return PaymentBeginResult.Failure($"Stripe cannot bill on a '{context.Interval.Type}' interval.");
        }

        try
        {
            // Shared with the one-time obligation of the same checkout: Stripe refuses to confirm a payment
            // intent with a payment method that belongs to a different customer, so a setup fee and the plan
            // it sets up have to be billed to one.
            var customerId = await _customerResolver.ResolveAsync(
                context.Session,
                attempt.SessionId,
                paymentMethodId,
                CheckoutPaymentDataKeys.GetValue(context.ProviderData, CustomerDataKey));

            // The recurring price is the plan's cycle amount, never what is due now. What is due now is smaller
            // whenever a first-cycle coupon applied, and zero during a trial; a price taken from it would bill
            // the discount forever, or nothing at all.
            var grossAmount = context.CycleAmount;
            var firstCycleDiscount = context.TrialDays is > 0 ? 0m : Math.Max(0m, context.CycleAmount - context.FirstCycleAmount);

            var response = await _subscriptionService.CreateAsync(new CreateSubscriptionRequest
            {
                CustomerId = customerId,
                PaymentMethodId = paymentMethodId,
                IdempotencyKey = attempt.IdempotencyKey,
                Metadata = new Dictionary<string, string>
                {
                    ["checkout_attempt_id"] = attempt.ItemId,
                    ["checkout_session_id"] = attempt.SessionId,
                    ["checkout_obligation_id"] = attempt.ObligationId ?? string.Empty,
                },
                BillingCycles = GetBillingCycleLimit(context.LineItems),

                // Stripe holds the trial and starts billing when it ends, so the schedule survives a restart
                // of this application.
                TrialDuration = context.TrialDays,
                TrialDurationType = DurationType.Day,
                DeferralDays = context.TrialDays,
                FirstCycleDiscount = firstCycleDiscount > 0m ? firstCycleDiscount : null,
                LineItems =
                [
                    new CreateSubscriptionLineItem
                    {
                        Quantity = 1,
                        Price = new SubscriptionInlinePrice
                        {
                            UnitAmount = grossAmount,
                            Currency = attempt.Currency,
                            Interval = interval,
                            IntervalCount = context.Interval.Duration <= 0 ? 1 : context.Interval.Duration,
                            ProductName = BuildProductName(context.LineItems),

                            // Naming the offer lets Stripe hold one price for it rather than a new one per
                            // customer. The amount is part of the key, so raising the price creates a new
                            // Stripe price instead of silently repricing everyone already subscribed to it.
                            LookupKey = BuildLookupKey(context, grossAmount, interval),
                        },
                    }
                ],
            });

            return new PaymentBeginResult
            {
                Succeeded = true,
                ProviderReference = response.Id,
                ClientSecret = response.ClientSecret,

                // A subscription that Stripe already activated needs nothing from the browser; only an
                // incomplete one does. Asking for confirmation that is not needed would stall the checkout.
                RequiresAction = response.RequiresAction,
            };
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to create a Stripe subscription for checkout attempt '{AttemptId}'.", attempt.ItemId);

            return PaymentBeginResult.Failure(exception.Message);
        }
    }

    /// <inheritdoc/>
    public async Task<RecurringCancelResult> CancelRecurringAsync(CancelRecurringPaymentContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrEmpty(context.ProviderSubscriptionId);

        try
        {
            var details = await _subscriptionService.CancelAsync(new CancelSubscriptionRequest
            {
                SubscriptionId = context.ProviderSubscriptionId,
                AtPeriodEnd = context.AtPeriodEnd,
                Reason = context.Reason,
            });

            return RecurringCancelResult.Success(context.AtPeriodEnd
                ? details?.CurrentPeriodEndUtc
                : details?.CanceledAtUtc);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to cancel Stripe subscription '{SubscriptionId}'.", context.ProviderSubscriptionId);

            return RecurringCancelResult.Failure(exception.Message);
        }
    }

    /// <inheritdoc/>
    public async Task<RecurringPauseResult> PauseRecurringAsync(PauseRecurringPaymentContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrEmpty(context.ProviderSubscriptionId);

        try
        {
            await _subscriptionService.PauseAsync(new PauseSubscriptionRequest
            {
                SubscriptionId = context.ProviderSubscriptionId,
                Paused = context.Paused,
                Reason = context.Reason,
            });

            return RecurringPauseResult.Success();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to {Action} collection on Stripe subscription '{SubscriptionId}'.", context.Paused ? "suspend" : "resume", context.ProviderSubscriptionId);

            return RecurringPauseResult.Failure(exception.Message);
        }
    }

    /// <inheritdoc/>
    public async Task<RecurringUpdateResult> UpdateRecurringAsync(UpdateRecurringPaymentContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrEmpty(context.ProviderSubscriptionId);
        ArgumentNullException.ThrowIfNull(context.Interval);

        var interval = MapInterval(context.Interval.Type);

        if (interval is null)
        {
            return RecurringUpdateResult.Failure($"Stripe cannot bill on a '{context.Interval.Type}' interval.");
        }

        try
        {
            var details = await _subscriptionService.UpdateAsync(CreateUpdateRequest(context, interval));

            return RecurringUpdateResult.Success(details?.CurrentPeriodEndUtc);
        }
        catch (StripeException exception) when (StripePaymentIntentService.IsFinal(exception.StripeError, exception.HttpStatusCode))
        {
            _logger.LogWarning(exception, "Stripe refused to change the subscription '{SubscriptionId}'.", context.ProviderSubscriptionId);

            var isPaymentRefused = exception.StripeError?.Type == "card_error" || exception.HttpStatusCode == HttpStatusCode.PaymentRequired;
            var refused = RecurringUpdateResult.Failure(isPaymentRefused ? S["The card was refused."] : S["Stripe did not accept the change."]);

            refused.IsPaymentRefused = isPaymentRefused;

            return refused;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to update Stripe subscription '{SubscriptionId}'.", context.ProviderSubscriptionId);

            var failure = RecurringUpdateResult.Failure(S["Stripe did not confirm the change."]);

            // Stripe may have made the change: only asking again with the same key tells.
            failure.IsUncertain = exception is StripeException or HttpRequestException or OperationCanceledException or IOException;

            return failure;
        }
    }

    /// <inheritdoc/>
    public async Task<RecurringChangePreview> PreviewUpdateAsync(UpdateRecurringPaymentContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrEmpty(context.ProviderSubscriptionId);
        ArgumentNullException.ThrowIfNull(context.Interval);

        if (MapInterval(context.Interval.Type) is not { } interval)
        {
            return RecurringChangePreview.Failure($"Stripe cannot bill on a '{context.Interval.Type}' interval.");
        }

        try
        {
            var preview = await _subscriptionService.PreviewUpdateAsync(CreateUpdateRequest(context, interval), cancellationToken);

            return new RecurringChangePreview
            {
                Succeeded = true,
                Charge = preview.Charge,
                Credit = preview.Credit,
                DueNow = preview.DueNow,
            };
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "Stripe could not say what changing the subscription '{SubscriptionId}' costs.", context.ProviderSubscriptionId);

            return RecurringChangePreview.Failure(S["Stripe could not say what the change costs."]);
        }
    }

    private static UpdateSubscriptionRequest CreateUpdateRequest(UpdateRecurringPaymentContext context, string interval)
        => new()
        {
            SubscriptionId = context.ProviderSubscriptionId,
            Quantity = context.Quantity <= 0 ? 1 : context.Quantity,
            IdempotencyKey = context.IdempotencyKey,
            ProrationBehavior = MapProration(context.Proration),
            ProrationUtc = context.ProrationUtc,
            FirstBillingUtc = context.FirstBillingUtc,
            RequiresPayment = context.RequiresPayment,
            Metadata = context.Metadata?.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal),
            Price = new SubscriptionInlinePrice
            {
                UnitAmount = context.Amount,
                Currency = context.Currency,
                Interval = interval,
                IntervalCount = context.Interval.Duration <= 0 ? 1 : context.Interval.Duration,
                ProductName = context.Description,
            },
        };

    // Stripe expects the interval as its own vocabulary, and it has no concept of an interval outside these
    // four. An unmappable one is reported rather than silently coerced into a different billing period.
    private static string MapInterval(DurationType durationType)
        => durationType switch
        {
            DurationType.Day => "day",
            DurationType.Week => "week",
            DurationType.Month => "month",
            DurationType.Year => "year",
            _ => null,
        };

    private static string MapProration(RecurringProrationBehavior proration)
        => proration switch
        {
            RecurringProrationBehavior.None => "none",
            RecurringProrationBehavior.AlwaysInvoice => "always_invoice",
            _ => "create_prorations",
        };

    // The lines in one interval group can each cap the number of cycles. The lowest cap wins, because
    // billing past any line's limit would charge for something the customer did not agree to.
    private static int? GetBillingCycleLimit(IEnumerable<CheckoutLineItem> lineItems)
    {
        int? limit = null;

        foreach (var lineItem in lineItems ?? [])
        {
            var cycles = lineItem.Plan?.BillingCycleLimit;

            if (cycles > 0 && (limit is null || cycles < limit))
            {
                limit = cycles;
            }
        }

        return limit;
    }

    // The product name is what the customer reads on their Stripe invoice, so it describes what they bought
    // rather than an internal identifier.
    private static string BuildProductName(IEnumerable<CheckoutLineItem> lineItems)
    {
        var descriptions = (lineItems ?? [])
            .Select(lineItem => lineItem.Description)
            .Where(description => !string.IsNullOrWhiteSpace(description))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        return descriptions.Length == 0 ? "Subscription" : string.Join(", ", descriptions);
    }

    // Only a group whose lines all come from the same fixed catalog price has a reusable offer. A custom
    // amount, or a group assembled from several lines, is priced inline.
    private static string BuildLookupKey(BeginRecurringPaymentContext context, decimal amount, string interval)
    {
        var priceIds = (context.LineItems ?? [])
            .Select(lineItem => lineItem.PriceId)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (priceIds.Length != 1 || string.IsNullOrEmpty(priceIds[0]))
        {
            return null;
        }

        var minor = StripeCurrency.ToMinorUnits(amount, context.Attempt.Currency);
        var count = context.Interval.Duration <= 0 ? 1 : context.Interval.Duration;

        return $"price_{priceIds[0]}_{context.Attempt.Currency?.ToLowerInvariant()}_{minor}_{interval}{count}";
    }
}
