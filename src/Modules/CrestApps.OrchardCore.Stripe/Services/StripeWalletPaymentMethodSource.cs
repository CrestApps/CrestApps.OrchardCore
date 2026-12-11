using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Stripe.Core;

namespace CrestApps.OrchardCore.Stripe.Services;

/// <summary>
/// The cards a signed-in buyer saved with Stripe at checkout (<see cref="IStripeWalletService"/>), offered to the buyer's
/// account and the self-service AI tools as Stripe's wallet.
/// </summary>
public sealed class StripeWalletPaymentMethodSource : IWalletPaymentMethodSource
{
    private readonly IStripeWalletService _walletService;

    public StripeWalletPaymentMethodSource(IStripeWalletService walletService)
    {
        _walletService = walletService;
    }

    /// <inheritdoc/>
    public string ProviderKey => StripeConstants.ProcessorKey;

    /// <inheritdoc/>
    public async Task<IReadOnlyList<WalletPaymentMethod>> ListAsync(string userId, CancellationToken cancellationToken = default)
        => [.. (await _walletService.ListCardsAsync(userId, cancellationToken)).Select(card => new WalletPaymentMethod
        {
            PaymentMethodReference = card.Id,
            Brand = card.Brand,
            Last4 = card.Last4,
            ExpirationMonth = card.ExpMonth,
            ExpirationYear = card.ExpYear,
        })];

    /// <inheritdoc/>
    public Task<bool> RemoveAsync(string userId, string paymentMethodReference, CancellationToken cancellationToken = default)
        => _walletService.RemoveCardAsync(userId, paymentMethodReference, cancellationToken);
}
