using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Marketplace;
using CrestApps.OrchardCore.Marketplace.Handlers;
using CrestApps.OrchardCore.Marketplace.Models;
using CrestApps.OrchardCore.Marketplace.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Tests.Disbursements;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Marketplace;

/// <summary>
/// A vendor's sale is recorded once, less the commission, held until released; a refund takes back its share; and a
/// payout sends what's released, order by order, as a disbursement through the Disbursements building block.
/// </summary>
public sealed partial class MarketplaceServiceTests
{
    private static readonly DateTime _now = new(2026, 10, 20, 12, 0, 0, DateTimeKind.Utc);

    private readonly List<VendorEarning> _earnings = [];
    private readonly List<VendorPayout> _payouts = [];
    private readonly Vendor _vendor = new() { ItemId = "v1", Name = "Northwind Pottery", PayoutsEnabled = true, StripeAccountId = "acct_1" };
    private readonly FakePayoutProvider _provider = new("Test");
    private DisbursementsTestContext _disbursements;
    private Order _order;
    private bool _failNextPayoutSave;
    private bool _failNextPayoutUpdate;

    [Fact]
    public async Task ASale_IsRecordedOnce_LessTheCommission_AndHeld()
    {
        var service = Create(new MarketplaceSettings { CommissionPercent = 10m, HoldDays = 7 });

        Assert.Equal(1, await service.RecordSaleAsync(_order, TestContext.Current.CancellationToken));
        Assert.Equal(0, await service.RecordSaleAsync(_order, TestContext.Current.CancellationToken));

        var sale = Assert.Single(_earnings);

        // The 60 mug pays 54 after its share of the 10 discount; the store keeps 5.40.
        Assert.Equal((54m, 5.4m, 48.6m), (sale.Gross, sale.Commission, sale.Net));
        Assert.Equal(VendorEarningStatus.Held, sale.Status);
        Assert.Equal(_now.AddDays(7), sale.HoldUntilUtc);
        Assert.True(sale.AwaitsFulfillment);
    }

    [Fact]
    public async Task ATestPayment_OnALiveStore_EarnsTheVendorNothing()
    {
        // Arrange: no money came in, so a payout would be the store's own.
        var service = Create(new MarketplaceSettings { CommissionPercent = 10m, HoldDays = 0 });
        _order.IsTestPayment = true;

        // Act and assert
        Assert.Equal(0, await service.RecordSaleAsync(_order, TestContext.Current.CancellationToken));
        Assert.Empty(_earnings);
    }

    [Fact]
    public async Task ASalePaidLater_IsRecordedOnceTheMoneyIsIn_WithItsHoldFromThen_AndWhatWasRefundedMeanwhile()
    {
        // Arrange: the buyer owes the order, and was given half of it back before paying the rest.
        var service = Create(new MarketplaceSettings { CommissionPercent = 10m, HoldDays = 7 });
        var handler = new MarketplaceOrderEventHandler(service);
        _order.PaymentDeferred = true;
        var refund = new OrderRefund { RefundId = "r1", Amount = 45m };

        // Act
        await handler.PaidAsync(new OrderPaidContext(_order), TestContext.Current.CancellationToken);
        _order.Refunds = [refund];
        await handler.RefundedAsync(new OrderRefundedContext(_order, refund), TestContext.Current.CancellationToken);
        var whileOwed = _earnings.Count;

        _order.PaymentSettledUtc = _now.AddDays(20);
        await handler.PaymentSettledAsync(new OrderPaidContext(_order), TestContext.Current.CancellationToken);
        await handler.PaymentSettledAsync(new OrderPaidContext(_order), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(0, whileOwed);
        Assert.Equal([48.6m, -24.3m], _earnings.Select(earning => earning.Net));
        Assert.All(_earnings, earning => Assert.Equal(_now.AddDays(27), earning.HoldUntilUtc));
    }

    [Fact]
    public async Task ARefund_TakesBackItsShare_AndAPayout_SendsWhatsLeft()
    {
        var service = Create(new MarketplaceSettings { CommissionPercent = 10m, HoldDays = 0 });

        await service.RecordSaleAsync(_order, TestContext.Current.CancellationToken);

        // Half of the 90 paid comes back: half of the vendor's 54 sale.
        await service.RecordRefundAsync(_order, new OrderRefund { RefundId = "r1", Amount = 45m }, TestContext.Current.CancellationToken);
        await service.RecordRefundAsync(_order, new OrderRefund { RefundId = "r1", Amount = 45m }, TestContext.Current.CancellationToken);

        Assert.Equal(2, _earnings.Count);
        Assert.Equal(-24.3m, _earnings[1].Net);

        // Not fulfilled yet: nothing is released.
        Assert.Equal(0, await service.ReleaseDueAsync(10, TestContext.Current.CancellationToken));

        _order.FulfillmentStatus = OrderFulfillmentStatus.Fulfilled;

        Assert.Equal(2, await service.ReleaseDueAsync(10, TestContext.Current.CancellationToken));

        var (paid, failures) = await service.PayOutAsync(_vendor, TestContext.Current.CancellationToken);

        Assert.Empty(failures);
        Assert.Equal(24.3m, paid);
        Assert.Equal((24.3m, "EUR"), (_provider.Amount, _provider.Currency));
        Assert.All(_earnings, earning => Assert.Equal(VendorEarningStatus.PaidOut, earning.Status));

        // The payout is a settled disbursement to the vendor for the order, and the transfer is its trace.
        var payout = Assert.Single(_payouts);
        var disbursement = Assert.Single(_disbursements.Store.Entries);
        Assert.Equal(VendorPayoutStatus.Paid, payout.Status);
        Assert.Equal(disbursement.ItemId, payout.DisbursementId);
        Assert.Equal("tr_1", payout.TransferId);
        Assert.Equal(DisbursementStatus.Settled, disbursement.Status);
        Assert.Equal((MarketplaceConstants.VendorPartyKind, "v1"), (disbursement.Payee.Kind, disbursement.Payee.Id));
        Assert.Equal((MarketplaceConstants.PayoutSourceKind, "o1", "v1"), (disbursement.SourceKind, disbursement.SourceId, disbursement.AccessScope));
        Assert.Equal(24.3m, disbursement.Amount);
    }

    [Fact]
    public async Task APayoutRetriedAfterItsSaveFailed_ReusesTheSameIdempotencyKey()
    {
        var service = Create(new MarketplaceSettings { CommissionPercent = 10m, HoldDays = 0, ReleaseOnFulfillment = false });

        await service.RecordSaleAsync(_order, TestContext.Current.CancellationToken);
        await service.ReleaseDueAsync(10, TestContext.Current.CancellationToken);

        // The transfer goes through, then recording that it was paid fails, so the earnings are still ready to pay out.
        _failNextPayoutUpdate = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.PayOutAsync(_vendor, TestContext.Current.CancellationToken));

        var firstKey = _provider.IdempotencyKey;

        await service.PayOutAsync(_vendor, TestContext.Current.CancellationToken);

        // The same key gives the same settled disbursement, so the vendor is never sent the money twice.
        Assert.False(string.IsNullOrEmpty(firstKey));
        Assert.Equal(1, _provider.Calls);
        Assert.Single(_disbursements.Store.Entries);
        Assert.Equal(VendorPayoutStatus.Paid, Assert.Single(_payouts).Status);
        Assert.Equal("tr_1", _payouts[0].TransferId);
    }

    [Fact]
    public async Task APayout_IsRecordedPendingWithItsKey_BeforeTheTransfer()
    {
        // Arrange
        var service = Create(new MarketplaceSettings { CommissionPercent = 10m, HoldDays = 0, ReleaseOnFulfillment = false });

        await service.RecordSaleAsync(_order, TestContext.Current.CancellationToken);
        await service.ReleaseDueAsync(10, TestContext.Current.CancellationToken);

        VendorPayout recordedBeforeTransfer = null;

        _provider.OnPay = key => recordedBeforeTransfer = _payouts.SingleOrDefault(payout => payout.IdempotencyKey == key);

        // Act
        await service.PayOutAsync(_vendor, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(recordedBeforeTransfer);
        Assert.True(_commits > 0);
        Assert.Equal(VendorPayoutStatus.Paid, Assert.Single(_payouts).Status);
    }

    [Fact]
    public async Task ARefundAfterThePayout_IsTakenOffTheNextPayout()
    {
        // Arrange
        var service = Create(new MarketplaceSettings { CommissionPercent = 10m, HoldDays = 0, ReleaseOnFulfillment = false });

        await service.RecordSaleAsync(_order, TestContext.Current.CancellationToken);
        await service.ReleaseDueAsync(10, TestContext.Current.CancellationToken);
        await service.PayOutAsync(_vendor, TestContext.Current.CancellationToken);

        // Half of the order comes back after the vendor was paid its 48.60: 24.30 is owed back.
        await service.RecordRefundAsync(_order, new OrderRefund { RefundId = "r1", Amount = 45m }, TestContext.Current.CancellationToken);

        // Then the vendor sells the same again on another order.
        var firstOrder = _order;

        _order = new Order
        {
            ItemId = "o2",
            OrderNumber = "261021-TEST",
            Currency = "EUR",
            Subtotal = firstOrder.Subtotal,
            Total = firstOrder.Total,
            PaidUtc = _now,
            Discounts = firstOrder.Discounts,
            Lines = firstOrder.Lines,
        };

        await service.RecordSaleAsync(_order, TestContext.Current.CancellationToken);
        await service.ReleaseDueAsync(10, TestContext.Current.CancellationToken);

        // Act
        var (paid, failures) = await service.PayOutAsync(_vendor, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(failures);
        Assert.Equal(24.3m, paid);
        Assert.Equal(24.3m, _provider.Amount);
        Assert.All(_earnings, earning => Assert.Equal(VendorEarningStatus.PaidOut, earning.Status));
    }

    /// <summary>
    /// SEC-C11: a debt was taken off a later payout only when that payout covered it whole, so a refund larger than any
    /// single later order was never recovered and the vendor kept both. Later payouts are now held back until it is.
    /// </summary>
    [Fact]
    public async Task ARefundLargerThanTheNextPayout_HoldsPayoutsBackUntilItIsCovered()
    {
        // Arrange: the 48.60 the vendor earned on the first order is paid out, then the whole order is refunded.
        var service = Create(new MarketplaceSettings { CommissionPercent = 10m, HoldDays = 0, ReleaseOnFulfillment = false });

        await service.RecordSaleAsync(_order, TestContext.Current.CancellationToken);
        await service.ReleaseDueAsync(10, TestContext.Current.CancellationToken);
        await service.PayOutAsync(_vendor, TestContext.Current.CancellationToken);
        await service.RecordRefundAsync(_order, new OrderRefund { RefundId = "r1", Amount = 90m }, TestContext.Current.CancellationToken);

        // Act: a smaller order (the vendor nets 27) does not cover the 48.60 owed.
        await SellAsync("o2", lineTotal: 30m);
        var (secondPaid, _) = await service.PayOutAsync(_vendor, TestContext.Current.CancellationToken);

        // Then another one does: 27 + 27 - 48.60.
        await SellAsync("o3", lineTotal: 30m);
        var (thirdPaid, failures) = await service.PayOutAsync(_vendor, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(0m, secondPaid);
        Assert.Empty(failures);
        Assert.Equal(5.4m, thirdPaid);
        Assert.Equal(5.4m, _provider.Amount);
        Assert.All(_earnings, earning => Assert.Equal(VendorEarningStatus.PaidOut, earning.Status));
    }

    /// <summary>
    /// SEC-C11: a payout whose transfer went through but was never marked paid (the run stopped in between) was matched
    /// again only when the next run planned exactly the same earnings, so a refund arriving meanwhile made it send a new
    /// transfer under a new key. A pending payout is now sent again as it was, with its own key, before anything new.
    /// </summary>
    [Fact]
    public async Task APendingPayout_IsSettledWithItsOwnKey_BeforeARefundThatArrivedMeanwhileIsPlanned()
    {
        // Arrange: the transfer of 48.60 goes through, then recording that it was paid fails.
        var service = Create(new MarketplaceSettings { CommissionPercent = 10m, HoldDays = 0, ReleaseOnFulfillment = false });

        await service.RecordSaleAsync(_order, TestContext.Current.CancellationToken);
        await service.ReleaseDueAsync(10, TestContext.Current.CancellationToken);

        _failNextPayoutUpdate = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.PayOutAsync(_vendor, TestContext.Current.CancellationToken));

        var firstKey = _provider.IdempotencyKey;

        // A refund of the same order arrives before the next run.
        await service.RecordRefundAsync(_order, new OrderRefund { RefundId = "r1", Amount = 45m }, TestContext.Current.CancellationToken);

        // Act
        await service.PayOutAsync(_vendor, TestContext.Current.CancellationToken);

        // Assert: the same transfer was asked for again, and nothing new was sent; the refund is owed back.
        Assert.Equal(firstKey, _provider.IdempotencyKey);
        Assert.Equal(48.6m, _provider.Amount);
        Assert.Equal(VendorPayoutStatus.Paid, Assert.Single(_payouts).Status);
        Assert.Equal(VendorEarningStatus.Available, _earnings.Single(earning => earning.Kind == VendorEarningKind.Refund).Status);
    }

    // Records and releases a sale of the vendor's mug on a new order.
    private async Task SellAsync(string orderId, decimal lineTotal)
    {
        var service = _service;

        _order = new Order
        {
            ItemId = orderId,
            OrderNumber = orderId.ToUpperInvariant(),
            Currency = "EUR",
            Subtotal = lineTotal,
            Total = lineTotal,
            PaidUtc = _now,
            Lines = [new OrderLine { LineId = "l1", ContentItemId = "mug", Title = "Mug", Quantity = 1, UnitPrice = lineTotal, LineTotal = lineTotal, ProductType = ProductType.Good }],
        };

        await service.RecordSaleAsync(_order, TestContext.Current.CancellationToken);
        await service.ReleaseDueAsync(10, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TwoPayoutsOfTheSameVendorAtOnce_PayOnce()
    {
        // Arrange
        var service = Create(new MarketplaceSettings { CommissionPercent = 10m, HoldDays = 0, ReleaseOnFulfillment = false });

        await service.RecordSaleAsync(_order, TestContext.Current.CancellationToken);
        await service.ReleaseDueAsync(10, TestContext.Current.CancellationToken);

        var transferStarted = new TaskCompletionSource();
        var finishTransfer = new TaskCompletionSource();

        // Only the first transfer waits, so a second one, if any were sent, would not hang the test.
        _provider.Gate = async () =>
        {
            if (_provider.Calls == 1)
            {
                transferStarted.TrySetResult();
                await finishTransfer.Task;
            }
        };

        // Act: the second starts while the first is in the middle of its transfer.
        var first = service.PayOutAsync(_vendor, TestContext.Current.CancellationToken);

        await transferStarted.Task;

        var second = Task.Run(() => service.PayOutAsync(_vendor, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);

        finishTransfer.SetResult();

        var results = await Task.WhenAll(first, second);

        // Assert: the second waited for the first, then found nothing left to pay.
        Assert.Equal(48.6m, results[0].Paid);
        Assert.Equal(0m, results[1].Paid);
        Assert.All(results, result => Assert.Empty(result.Failures));
        Assert.Equal(1, _provider.Calls);
        Assert.Single(_disbursements.Store.Entries);
        Assert.Equal(VendorPayoutStatus.Paid, Assert.Single(_payouts).Status);
    }

    [Fact]
    public async Task APayoutRetriedAfterTheProviderRefusedIt_UsesANewIdempotencyKey()
    {
        var service = Create(new MarketplaceSettings { CommissionPercent = 10m, HoldDays = 0, ReleaseOnFulfillment = false });

        await service.RecordSaleAsync(_order, TestContext.Current.CancellationToken);
        await service.ReleaseDueAsync(10, TestContext.Current.CancellationToken);

        _provider.Failure = "Insufficient funds.";

        await service.PayOutAsync(_vendor, TestContext.Current.CancellationToken);

        var refusedKey = _provider.IdempotencyKey;

        _provider.Failure = null;

        await service.PayOutAsync(_vendor, TestContext.Current.CancellationToken);

        // The provider keeps a refused request's answer for its key, so the next try must not reuse it.
        Assert.NotEqual(refusedKey, _provider.IdempotencyKey);
        Assert.Equal([VendorPayoutStatus.Failed, VendorPayoutStatus.Paid], _payouts.Select(payout => payout.Status));
        Assert.Equal("Insufficient funds.", _payouts[0].Failure);
        Assert.Equal([DisbursementStatus.Failed, DisbursementStatus.Settled], _disbursements.Store.Entries.Select(entry => entry.Status));
    }

    /// <summary>
    /// SEC-C11 on disbursements: a transfer whose outcome the provider didn't say leaves its disbursement submitted and the
    /// payout pending with its key. The next run asks the provider before giving up on it, and finds the transfer it made.
    /// </summary>
    [Fact]
    public async Task APayoutWhoseOutcomeIsUnknown_StaysPending_AndIsFoundAtTheProvider_NotSentAgain()
    {
        // Arrange
        var service = Create(new MarketplaceSettings { CommissionPercent = 10m, HoldDays = 0, ReleaseOnFulfillment = false });

        await service.RecordSaleAsync(_order, TestContext.Current.CancellationToken);
        await service.ReleaseDueAsync(10, TestContext.Current.CancellationToken);

        _provider.OutcomeUnknown = true;
        _provider.MadeWhenUnknown = true;

        var (firstPaid, firstFailures) = await service.PayOutAsync(_vendor, TestContext.Current.CancellationToken);

        Assert.Equal(0m, firstPaid);
        Assert.Single(firstFailures);
        Assert.Equal(VendorPayoutStatus.Pending, Assert.Single(_payouts).Status);
        Assert.Equal(DisbursementStatus.Submitted, Assert.Single(_disbursements.Store.Entries).Status);
        Assert.All(_earnings, earning => Assert.Equal(VendorEarningStatus.Available, earning.Status));

        _provider.OutcomeUnknown = false;

        // Act
        var (paid, failures) = await service.PayOutAsync(_vendor, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(failures);
        Assert.Equal(48.6m, paid);
        Assert.Equal(1, _provider.Calls);
        Assert.Equal(1, _provider.FindCalls);
        Assert.Equal(VendorPayoutStatus.Paid, Assert.Single(_payouts).Status);
        Assert.Equal(DisbursementStatus.Settled, Assert.Single(_disbursements.Store.Entries).Status);
        Assert.All(_earnings, earning => Assert.Equal(VendorEarningStatus.PaidOut, earning.Status));
    }

    /// <summary>
    /// When the provider has no transfer for a payout whose outcome was unknown, that proves nothing (review 10, A2): the
    /// payout stays pending under its key. Only once staff confirm, after the review time, that no transfer was made is
    /// the disbursement failed, and the next try made under a new key.
    /// </summary>
    [Fact]
    public async Task APayoutWhoseOutcomeIsUnknown_AndThatTheProviderNeverMade_StaysPending_UntilStaffConfirmIt_ThenIsSentWithANewKey()
    {
        // Arrange
        var service = Create(new MarketplaceSettings { CommissionPercent = 10m, HoldDays = 0, ReleaseOnFulfillment = false });

        await service.RecordSaleAsync(_order, TestContext.Current.CancellationToken);
        await service.ReleaseDueAsync(10, TestContext.Current.CancellationToken);

        _provider.OutcomeUnknown = true;

        await service.PayOutAsync(_vendor, TestContext.Current.CancellationToken);

        var firstKey = _provider.IdempotencyKey;

        _provider.OutcomeUnknown = false;

        // Act: the next runs find no transfer and keep the payout pending.
        var (secondPaid, secondFailures) = await service.PayOutAsync(_vendor, TestContext.Current.CancellationToken);

        _utcNow = _now.AddDays(1);

        var (thirdPaid, _) = await service.PayOutAsync(_vendor, TestContext.Current.CancellationToken);
        var tooSoon = await service.ConfirmNoTransferAsync(_vendor, _payouts[0].ItemId, TestContext.Current.CancellationToken);

        Assert.Equal(0m, secondPaid + thirdPaid);
        Assert.Single(secondFailures);
        Assert.NotNull(tooSoon);
        Assert.Equal(1, _provider.Calls);
        Assert.Equal(VendorPayoutStatus.Pending, Assert.Single(_payouts).Status);
        Assert.Equal(_now, _payouts[0].UnconfirmedSinceUtc);
        Assert.Equal(DisbursementStatus.Submitted, Assert.Single(_disbursements.Store.Entries).Status);

        _utcNow = _now.Add(MarketplaceService.UnconfirmedPayoutReviewAfter);

        var confirmed = await service.ConfirmNoTransferAsync(_vendor, _payouts[0].ItemId, TestContext.Current.CancellationToken);
        var (paid, failures) = await service.PayOutAsync(_vendor, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(confirmed);
        Assert.Empty(failures);
        Assert.Equal(48.6m, paid);
        Assert.NotEqual(firstKey, _provider.IdempotencyKey);
        Assert.Equal(2, _provider.Calls);
        Assert.Equal([VendorPayoutStatus.Failed, VendorPayoutStatus.Paid], _payouts.Select(payout => payout.Status));
        Assert.Equal([DisbursementStatus.Failed, DisbursementStatus.Settled], _disbursements.Store.Entries.Select(entry => entry.Status));
    }

    /// <summary>
    /// Staff can't mark a payout as not made while the provider shows its transfer: the next run records it paid instead.
    /// </summary>
    [Fact]
    public async Task ConfirmingNoTransfer_ForAPayoutTheProviderNowHas_ChangesNothing()
    {
        // Arrange
        var service = Create(new MarketplaceSettings { CommissionPercent = 10m, HoldDays = 0, ReleaseOnFulfillment = false });

        await service.RecordSaleAsync(_order, TestContext.Current.CancellationToken);
        await service.ReleaseDueAsync(10, TestContext.Current.CancellationToken);

        _provider.OutcomeUnknown = true;

        await service.PayOutAsync(_vendor, TestContext.Current.CancellationToken);
        await service.PayOutAsync(_vendor, TestContext.Current.CancellationToken);

        // The transfer turns up at the provider later, as when it finishes a request during incident recovery.
        _provider.MarkTransferred(_provider.IdempotencyKey);
        _utcNow = _now.Add(MarketplaceService.UnconfirmedPayoutReviewAfter);

        // Act
        var refused = await service.ConfirmNoTransferAsync(_vendor, _payouts[0].ItemId, TestContext.Current.CancellationToken);
        var (paid, _) = await service.PayOutAsync(_vendor, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(refused);
        Assert.Equal(48.6m, paid);
        Assert.Equal(1, _provider.Calls);
        Assert.Equal(VendorPayoutStatus.Paid, Assert.Single(_payouts).Status);
        Assert.Equal(DisbursementStatus.Settled, Assert.Single(_disbursements.Store.Entries).Status);
    }

    [Fact]
    public async Task APayout_UsesTheProviderNamedInTheSettings()
    {
        var other = new FakePayoutProvider("Other");
        var service = Create(new MarketplaceSettings { CommissionPercent = 10m, HoldDays = 0, ReleaseOnFulfillment = false, PayoutProvider = "Other" }, other);

        await service.RecordSaleAsync(_order, TestContext.Current.CancellationToken);
        await service.ReleaseDueAsync(10, TestContext.Current.CancellationToken);

        var (paid, failures) = await service.PayOutAsync(_vendor, TestContext.Current.CancellationToken);

        Assert.Empty(failures);
        Assert.Equal(48.6m, paid);
        Assert.Equal(48.6m, other.Amount);
        Assert.Null(_provider.Currency);
    }

    [Fact]
    public async Task APayout_WithSeveralProvidersAndNoneNamed_IsntSent()
    {
        var other = new FakePayoutProvider("Other");
        var service = Create(new MarketplaceSettings { CommissionPercent = 10m, HoldDays = 0, ReleaseOnFulfillment = false }, other);

        await service.RecordSaleAsync(_order, TestContext.Current.CancellationToken);
        await service.ReleaseDueAsync(10, TestContext.Current.CancellationToken);

        var (paid, failures) = await service.PayOutAsync(_vendor, TestContext.Current.CancellationToken);

        Assert.Equal(0m, paid);
        Assert.Single(failures);
        Assert.Null(_provider.Currency);
        Assert.Null(other.Currency);
    }

    [Fact]
    public async Task APayout_WithoutDisbursements_IsntSent_AndSaysWhy()
    {
        var service = Create(new MarketplaceSettings { CommissionPercent = 10m, HoldDays = 0, ReleaseOnFulfillment = false }, withDisbursements: false);

        await service.RecordSaleAsync(_order, TestContext.Current.CancellationToken);
        await service.ReleaseDueAsync(10, TestContext.Current.CancellationToken);

        var (paid, failures) = await service.PayOutAsync(_vendor, TestContext.Current.CancellationToken);

        Assert.Equal(0m, paid);
        Assert.Contains("Disbursements", Assert.Single(failures), StringComparison.Ordinal);
        Assert.False(service.CanPayOut);
        Assert.Null(_provider.Currency);
    }

    [Fact]
    public async Task AVendorWithoutAPayoutAccount_IsntPaidOut()
    {
        var service = Create(new MarketplaceSettings());

        _vendor.PayoutsEnabled = false;

        var (paid, failures) = await service.PayOutAsync(_vendor, TestContext.Current.CancellationToken);

        Assert.Equal(0m, paid);
        Assert.Single(failures);
        Assert.Null(_provider.Currency);
    }

    private MarketplaceService Create(MarketplaceSettings settings, params IVendorPayoutProvider[] otherProviders)
        => Create(settings, true, otherProviders);

    private MarketplaceService Create(MarketplaceSettings settings, bool withDisbursements, params IVendorPayoutProvider[] otherProviders)
    {
        _disbursements = new DisbursementsTestContext([_provider, .. otherProviders]);
        _disbursements.Banking.Now = _now;

        var mug = new ContentItem { ContentItemId = "mug" };

        mug.Weld(new VendorPart { VendorId = _vendor.ItemId });

        _order = new Order
        {
            ItemId = "o1",
            OrderNumber = "261020-TEST",
            Currency = "EUR",
            Subtotal = 100m,
            Total = 90m,
            PaidUtc = _now,
            FulfillmentStatus = OrderFulfillmentStatus.Unfulfilled,
            Discounts = [new OrderDiscount { Amount = 10m }],
            Lines =
            [
                new OrderLine { LineId = "l1", ContentItemId = "mug", Title = "Mug", Quantity = 1, UnitPrice = 60m, LineTotal = 60m, ProductType = ProductType.Good },
                new OrderLine { LineId = "l2", ContentItemId = "own", Title = "Store's own", Quantity = 1, UnitPrice = 40m, LineTotal = 40m },
            ],
        };

        var vendors = new Mock<IVendorStore>();
        vendors.Setup(store => store.FindByIdAsync("v1", It.IsAny<CancellationToken>())).ReturnsAsync(_vendor);

        var earnings = new Mock<IVendorEarningStore>();
        earnings.Setup(store => store.ListByOrderAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string orderId, CancellationToken _) => [.. _earnings.Where(earning => earning.OrderId == orderId)]);
        earnings.Setup(store => store.ListByStatusAsync(It.IsAny<VendorEarningStatus>(), It.IsAny<DateTime?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((VendorEarningStatus status, DateTime? before, int _, CancellationToken _) => [.. _earnings.Where(earning => earning.Status == status && (before is null || earning.HoldUntilUtc <= before))]);
        earnings.Setup(store => store.ListAvailableAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string vendorId, CancellationToken _) => [.. _earnings.Where(earning => earning.VendorId == vendorId && earning.Status == VendorEarningStatus.Available)]);
        earnings.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => _earnings.FirstOrDefault(earning => earning.ItemId == id));
        earnings.Setup(store => store.CreateAsync(It.IsAny<VendorEarning>(), It.IsAny<CancellationToken>()))
            .Callback((VendorEarning earning, CancellationToken _) => _earnings.Add(earning))
            .Returns(ValueTask.CompletedTask);
        earnings.Setup(store => store.UpdateAsync(It.IsAny<VendorEarning>(), It.IsAny<CancellationToken>())).Returns(ValueTask.CompletedTask);

        var payouts = new Mock<IVendorPayoutStore>();
        payouts.Setup(store => store.CreateAsync(It.IsAny<VendorPayout>(), It.IsAny<CancellationToken>()))
            .Returns((VendorPayout payout, CancellationToken _) =>
            {
                if (_failNextPayoutSave)
                {
                    _failNextPayoutSave = false;

                    throw new InvalidOperationException("The save failed.");
                }

                _payouts.Add(payout);

                return ValueTask.CompletedTask;
            });
        payouts.Setup(store => store.UpdateAsync(It.IsAny<VendorPayout>(), It.IsAny<CancellationToken>()))
            .Returns((VendorPayout payout, CancellationToken _) =>
            {
                if (_failNextPayoutUpdate)
                {
                    _failNextPayoutUpdate = false;

                    // The payout stays as it was stored, pending, as a rolled-back save would leave it.
                    payout.Status = VendorPayoutStatus.Pending;
                    payout.TransferId = null;

                    throw new InvalidOperationException("The save failed.");
                }

                return ValueTask.CompletedTask;
            });
        payouts.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => _payouts.FirstOrDefault(payout => payout.ItemId == id));
        payouts.Setup(store => store.ListByVendorAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string vendorId, int _, CancellationToken _) => [.. _payouts.Where(payout => payout.VendorId == vendorId)]);

        var content = new Mock<IContentManager>();
        content.Setup(manager => manager.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()))
            .ReturnsAsync((string id, VersionOptions _) => id == "mug" ? mug : new ContentItem { ContentItemId = id });

        var orders = new Mock<IOrderStore>();
        orders.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => _order);

        var siteSettings = new Mock<ISite>();
        siteSettings.Setup(value => value.GetOrCreate<MarketplaceSettings>()).Returns(settings);

        var site = new Mock<ISiteService>();
        site.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(siteSettings.Object);

        var clock = new Mock<IClock>();
        clock.Setup(c => c.UtcNow).Returns(() => _utcNow);

        var session = new Mock<global::YesSql.ISession>();
        session.Setup(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                _commits++;

                return Task.CompletedTask;
            });

        return _service = new MarketplaceService(
            vendors.Object,
            earnings.Object,
            payouts.Object,
            content.Object,
            orders.Object,
            site.Object,
            [_provider, .. otherProviders],
            new MarketplacePayoutServices(
                withDisbursements ? [_disbursements.Service] : [],
                withDisbursements ? [_disbursements.Manager] : [],
                withDisbursements ? [_disbursements.Batches] : [],
                _disbursements.Locks,
                session.Object),
            new FixedOffsetLocalClock(() => _utcNow, TimeSpan.Zero),
            clock.Object,
            NullLogger<MarketplaceService>.Instance,
            new CrestApps.OrchardCore.Tests.Telephony.Doubles.PassThroughStringLocalizer<MarketplaceService>());
    }

    private int _commits;
    private DateTime _utcNow = _now;
    private MarketplaceService _service;

    private sealed class FakePayoutProvider : IVendorPayoutProvider
    {
        public FakePayoutProvider(string name)
        {
            Name = name;
        }

        public string Name { get; }

        public LocalizedString DisplayName
            => new(Name, Name);

        public string Method
            => "Transfer" + Name;

        public decimal Amount { get; private set; }

        public string Currency { get; private set; }

        public string IdempotencyKey { get; private set; }

        public int Calls { get; private set; }

        public string Failure { get; set; }

        public Action<string> OnPay { get; set; }

        public Func<Task> Gate { get; set; }

        // Answers that whether the transfer was made isn't known, as a provider does on a timeout or a server error.
        public bool OutcomeUnknown { get; set; }

        // With OutcomeUnknown: the transfer was made all the same, and only the answer was lost.
        public bool MadeWhenUnknown { get; set; }

        public async Task<DisbursementSubmitResult> SubmitAsync(DisbursementBatch batch, IReadOnlyList<Disbursement> disbursements, CancellationToken cancellationToken = default)
        {
            var result = new DisbursementSubmitResult { Succeeded = true };

            foreach (var disbursement in disbursements)
            {
                Calls++;
                Amount = disbursement.Amount;
                Currency = disbursement.Currency;
                IdempotencyKey = disbursement.IdempotencyKey;
                OnPay?.Invoke(disbursement.IdempotencyKey);

                if (Gate is not null)
                {
                    await Gate();
                }

                if (OutcomeUnknown)
                {
                    if (MadeWhenUnknown)
                    {
                        _transferred.Add(disbursement.IdempotencyKey);
                    }

                    result.Statuses[disbursement.ItemId] = DisbursementStatus.Submitted;
                }
                else if (Failure is null)
                {
                    _transferred.Add(disbursement.IdempotencyKey);
                    result.Statuses[disbursement.ItemId] = DisbursementStatus.Settled;
                    result.TraceNumbers[disbursement.ItemId] = "tr_1";
                }
                else
                {
                    result.Statuses[disbursement.ItemId] = DisbursementStatus.Failed;
                    result.FailureReasons[disbursement.ItemId] = Failure;
                }
            }

            return result;
        }

        // Like a provider's own records: the transfers made, by the key that asked for them.
        public Task<VendorPayoutResult> FindTransferAsync(Disbursement disbursement, CancellationToken cancellationToken = default)
        {
            FindCalls++;

            return Task.FromResult(_transferred.Contains(disbursement.IdempotencyKey) ? VendorPayoutResult.Paid("tr_1") : null);
        }

        public int FindCalls { get; private set; }

        public void MarkTransferred(string idempotencyKey)
            => _transferred.Add(idempotencyKey);

        private readonly HashSet<string> _transferred = new(StringComparer.Ordinal);
    }
}
