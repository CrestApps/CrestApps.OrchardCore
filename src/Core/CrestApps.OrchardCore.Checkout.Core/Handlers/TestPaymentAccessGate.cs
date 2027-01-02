using CrestApps.OrchardCore.Checkout.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Checkout.Core.Handlers;

/// <summary>
/// Refuses a payment with a test provider that runs beside the live ones to anyone who may not use it. The payment step and
/// the API leave such a provider out, but a request can name any provider, so this is what enforces it.
/// </summary>
public sealed class TestPaymentAccessGate : ICheckoutPaymentGate
{
    private readonly ICheckoutPaymentProviderResolver _providerResolver;
    private readonly ITestPaymentAccess _testPaymentAccess;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TestPaymentAccessGate"/> class.
    /// </summary>
    /// <param name="providerResolver">The payment provider resolver.</param>
    /// <param name="testPaymentAccess">Says whether the current person may use test providers.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TestPaymentAccessGate(
        ICheckoutPaymentProviderResolver providerResolver,
        ITestPaymentAccess testPaymentAccess,
        IStringLocalizer<TestPaymentAccessGate> stringLocalizer)
    {
        _providerResolver = providerResolver;
        _testPaymentAccess = testPaymentAccess;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task BeginningAsync(CheckoutPaymentBeginningContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (string.IsNullOrEmpty(context.ProviderKey) ||
            _providerResolver.GetProvider(context.ProviderKey)?.Capabilities?.RequiresTestPaymentAccess != true ||
            await _testPaymentAccess.IsAllowedAsync(cancellationToken))
        {
            return;
        }

        context.Refuse(S["The selected payment method is not available."]);
    }
}
