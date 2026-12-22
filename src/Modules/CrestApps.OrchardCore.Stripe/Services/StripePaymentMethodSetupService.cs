using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Core.Models;
using Stripe;
using Stripe.Checkout;

namespace CrestApps.OrchardCore.Stripe.Services;

/// <summary>
/// Implements <see cref="IStripePaymentMethodSetupService"/> with Stripe Checkout Sessions in setup mode.
/// </summary>
public sealed class StripePaymentMethodSetupService : IStripePaymentMethodSetupService
{
    private const string SetupMode = "setup";
    private const string OffSessionUsage = "off_session";

    private readonly SessionService _sessionService;

    /// <summary>
    /// Initializes a new instance of the <see cref="StripePaymentMethodSetupService"/> class.
    /// </summary>
    /// <param name="stripeClient">The Stripe client used to call the Stripe API.</param>
    public StripePaymentMethodSetupService(StripeClient stripeClient)
    {
        _sessionService = new SessionService(stripeClient);
    }

    /// <inheritdoc/>
    public async Task<CreatePaymentMethodSetupResponse> CreateAsync(CreatePaymentMethodSetupRequest model)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentException.ThrowIfNullOrEmpty(model.CustomerId);
        ArgumentException.ThrowIfNullOrEmpty(model.SuccessUrl);

        var session = await _sessionService.CreateAsync(new SessionCreateOptions
        {
            Mode = SetupMode,
            Customer = model.CustomerId,

            // Only a card is described and charged later by this module.
            AllowedPaymentMethodTypes = ["card"],
            SuccessUrl = model.SuccessUrl,
            CancelUrl = model.CancelUrl,
            Metadata = model.Metadata,
        }, model.ToRequestOptions());

        return new CreatePaymentMethodSetupResponse
        {
            Id = session.Id,
            Url = session.Url,
        };
    }

    /// <inheritdoc/>
    public async Task<PaymentMethodSetupDetails> RetrieveAsync(string setupId)
    {
        ArgumentException.ThrowIfNullOrEmpty(setupId);

        Session session;

        try
        {
            session = await _sessionService.GetAsync(setupId, new SessionGetOptions
            {
                Expand = ["setup_intent"],
            });
        }
        catch (StripeException exception) when (exception.StripeError?.Code == "resource_missing")
        {
            return null;
        }

        var intent = session.SetupIntent;

        return new PaymentMethodSetupDetails
        {
            Id = session.Id,
            IsComplete = session.Mode == SetupMode &&
                session.Status == "complete" &&
                intent?.Status == "succeeded" &&
                intent.Usage == OffSessionUsage,
            CustomerId = intent?.CustomerId ?? session.CustomerId,
            PaymentMethodId = intent?.PaymentMethodId,
            LiveMode = session.Livemode,
            Metadata = session.Metadata,
        };
    }
}
