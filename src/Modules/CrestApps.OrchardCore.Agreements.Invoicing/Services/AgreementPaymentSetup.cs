using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Checkout.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Tells whether the account of an agreement can be charged: it, or whoever pays for it, has a default payment
/// method that hasn't expired and belongs to the mode, live or test, its provider is in.
/// </summary>
internal sealed class AgreementPaymentSetup
{
    private readonly IServiceProvider _services;

    public AgreementPaymentSetup(IServiceProvider services)
    {
        _services = services;
    }

    /// <summary>
    /// Tells whether the account of an agreement can be charged.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether it can; never without Checkout, which keeps the payment methods.</returns>
    public async Task<bool> CanChargeAsync(Agreement agreement, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        if (string.IsNullOrEmpty(agreement.AccountId) || _services.GetService<ISavedPaymentMethodStore>() is not { } methods)
        {
            return false;
        }

        // The same owners, and the same choice, as when an invoice is charged.
        var payer = AgreementInvoiceBuilder.PayerOf(agreement);
        var owners = _services.GetService<IPaymentMethodOwnerResolver>() is { } resolver
            ? await resolver.GetOwnersAsync(payer, cancellationToken)
            : [payer];

        return await TransactionPaymentMethodOwners.GetDefaultAsync(methods, owners, cancellationToken) is { PaymentMethod: { } card }
            && !card.IsExpired(_services.GetRequiredService<IClock>().UtcNow)
            && card.IsOfCurrentMode(_services.GetServices<ICheckoutGatewayModeProvider>());
    }
}
