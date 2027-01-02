using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Stripe.Core;

namespace CrestApps.OrchardCore.Stripe.Services;

/// <summary>
/// What a client needs to confirm a payment of <see cref="StripeTestCheckoutPaymentProvider"/> itself: the same values as for
/// a live payment, with the test publishable key.
/// </summary>
internal sealed class StripeTestCheckoutClientConfigurationProvider : ICheckoutPaymentClientConfigurationProvider
{
    private readonly StripeTestGateway _gateway;

    public StripeTestCheckoutClientConfigurationProvider(StripeTestGateway gateway)
    {
        _gateway = gateway;
    }

    public string ProviderKey
        => StripeConstants.TestProcessorKey;

    public Task<IReadOnlyDictionary<string, string>> GetAsync(ICheckoutFlowSession session, CancellationToken cancellationToken = default)
        => Task.FromResult(StripeCheckoutClientConfigurationProvider.Describe(_gateway.Options, session));
}
