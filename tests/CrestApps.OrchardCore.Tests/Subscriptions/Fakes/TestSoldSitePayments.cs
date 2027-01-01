using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Tests.Transactions;
using CrestApps.OrchardCore.Transactions.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.Subscriptions.Fakes;

/// <summary>
/// Creates a <see cref="SoldSitePayments"/> over in-memory stores, where "PayLater" is the payment method that defers, and
/// "OnAccount" the balance that is owed later.
/// </summary>
internal static class TestSoldSitePayments
{
    public const string PayLater = "PayLater";

    public const string OnAccount = "OnAccount";

    public static SoldSitePayments Create(
        FakeTransactionStore transactions = null,
        InMemoryInstallmentPlanStore plans = null,
        InMemoryPaymentAttemptStore attempts = null,
        CheckoutTenderHold[] redeemed = null,
        bool paymentMethodsAreOff = false)
    {
        var ledger = new Mock<ICheckoutTenderLedger>();
        ledger
            .Setup(tenders => tenders.GetRedeemedAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string sessionId, CancellationToken _) => (redeemed ?? []).Where(hold => hold.SessionId == sessionId).ToArray());

        return new SoldSitePayments(
            attempts ?? new InMemoryPaymentAttemptStore(),
            ledger.Object,
            paymentMethodsAreOff ? [] : [Mock.Of<ICheckoutTenderProvider>(provider => provider.Key == OnAccount && provider.DefersPayment)],
            paymentMethodsAreOff ? Mock.Of<ICheckoutPaymentProviderResolver>() : new FakePaymentProviderResolver(PayLater),
            transactions is null ? [] : [transactions],
            plans is null ? [] : [plans]);
    }
}
