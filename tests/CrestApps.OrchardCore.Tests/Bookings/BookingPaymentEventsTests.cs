using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Bookings;
using CrestApps.OrchardCore.Bookings.Handlers;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;
using CrestApps.OrchardCore.Bookings.Workflows;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Bookings;

/// <summary>
/// Bookings report each payment, declined balance charge and refund to the payment handlers once, and the workflow events
/// get the booking and the money in their input.
/// </summary>
public sealed class BookingPaymentEventsTests
{
    private static readonly DateTime _now = new(2026, 10, 20, 12, 0, 0, DateTimeKind.Utc);

    private readonly List<Booking> _bookings = [];
    private readonly List<BookingSlot> _slots = [];
    private readonly RecordingPaymentHandler _recorder = new();
    private BookingBalance _balance;
    private ContentItem _tour;

    [Fact]
    public async Task ConfirmPaidAsync_ABookingPaidAfterItsHoldRanOut_AndItsDatesFull_IsConfirmedOverCapacity_AndReported()
    {
        // Arrange: the hold ran out and someone else took the last place.
        UseTour(capacity: 1, sold: 1);
        _bookings.Add(NewBooking("b1", BookingStatus.Expired, total: 300m));
        var oversold = new List<string>();

        // Act
        await CreateService().ConfirmPaidAsync(NewOrder(), oversold.Add, TestContext.Current.CancellationToken);

        // Assert: the buyer paid, so it's booked; its seat counts as taken, and staff are told.
        Assert.Equal(BookingStatus.Confirmed, _bookings[0].Status);
        Assert.Null(_bookings[0].HoldExpiresUtc);
        Assert.Equal((0, 2), (_slots[0].Held, _slots[0].Sold));
        Assert.Equal(["City tour (1 places), whose dates are full"], oversold);
        Assert.Single(_recorder.Received);
    }

    [Fact]
    public async Task ConfirmPaidAsync_ABookingPaidAfterItsHoldRanOut_WithRoomLeft_TakesItsDatesAgain()
    {
        UseTour(capacity: 4, sold: 1);
        _bookings.Add(NewBooking("b1", BookingStatus.Expired, total: 300m));
        var oversold = new List<string>();

        await CreateService().ConfirmPaidAsync(NewOrder(), oversold.Add, TestContext.Current.CancellationToken);

        Assert.Equal(BookingStatus.Confirmed, _bookings[0].Status);
        Assert.Equal((0, 2), (_slots[0].Held, _slots[0].Sold));
        Assert.Empty(oversold);
    }

    [Fact]
    public async Task RenewHoldsAsync_RefusesThePayment_WhenTheDatesOfABookingWhoseHoldRanOutAreFull()
    {
        // Arrange
        UseTour(capacity: 1, sold: 1);
        _bookings.Add(NewBooking("b1", BookingStatus.Expired, total: 300m));

        // Act
        var problem = await CreateService().RenewHoldsAsync(NewOrder(), TestContext.Current.CancellationToken);

        // Assert: nothing is held, and the buyer isn't charged.
        Assert.Equal("The time we held City tour for ran out, and those dates are full now. You weren't charged.", problem);
        Assert.Equal(BookingStatus.Expired, _bookings[0].Status);
        Assert.Equal((0, 1), (_slots[0].Held, _slots[0].Sold));
    }

    [Fact]
    public async Task RenewHoldsAsync_GivesBackTheDatesItTookAgain_WhenAnotherBookingOfTheOrderIsRefused()
    {
        // Arrange: both holds ran out; the 9th still has room, the 10th is full now.
        UseTour(capacity: 4, sold: 0);
        _slots.Add(new BookingSlot { ItemId = "s2", ContentItemId = "tour", SlotKey = "2026-12-10", Capacity = 1, Sold = 1 });
        _bookings.Add(NewBooking("b1", BookingStatus.Expired, total: 300m));
        var full = NewBooking("b2", BookingStatus.Expired, total: 200m);
        full.SlotKeys = ["2026-12-10"];
        _bookings.Add(full);

        // Act
        var problem = await CreateService().RenewHoldsAsync(NewOrder(), TestContext.Current.CancellationToken);

        // Assert: the payment is refused, and the order holds nothing.
        Assert.NotNull(problem);
        Assert.All(_bookings, booking => Assert.Equal(BookingStatus.Expired, booking.Status));
        Assert.Equal((0, 0), (_slots[0].Held, _slots[0].Sold));
        Assert.Equal((0, 1), (_slots[1].Held, _slots[1].Sold));
    }

    [Fact]
    public async Task RenewHoldsAsync_TakesTheDatesAgain_WhenThereIsStillRoom_AndKeepsLiveHoldsForThePayment()
    {
        // Arrange: one booking's hold ran out, the other's time is up but its dates weren't given back yet.
        UseTour(capacity: 4, sold: 0);
        _slots[0].Held = 1;
        _bookings.Add(NewBooking("b1", BookingStatus.Expired, total: 300m));
        var live = NewBooking("b2", BookingStatus.Held, total: 200m);
        live.HoldExpiresUtc = _now.AddMinutes(-1);
        _bookings.Add(live);

        // Act
        var problem = await CreateService().RenewHoldsAsync(NewOrder(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(problem);
        Assert.Equal(BookingStatus.Held, _bookings[0].Status);
        Assert.Equal(_now.Add(BookingService.HoldTime), _bookings[0].HoldExpiresUtc);
        Assert.Equal(_now.Add(BookingService.HoldTime), live.HoldExpiresUtc);
        Assert.Equal(2, _slots[0].Held);
    }

    [Fact]
    public async Task ConfirmPaidAsync_ReportsTheFullPaymentOnce_WhenTheOrderIsReportedPaidTwice()
    {
        // Arrange
        _bookings.Add(NewBooking("b1", BookingStatus.Held, total: 300m));
        _bookings.Add(NewBooking("b2", BookingStatus.Held, total: 200m));

        var service = CreateService();
        var order = NewOrder();

        // Act
        await service.ConfirmPaidAsync(order, TestContext.Current.CancellationToken);
        await service.ConfirmPaidAsync(order, TestContext.Current.CancellationToken);

        // Assert
        var received = Assert.Single(_recorder.Received);

        Assert.Equal(BookingPaymentKind.FullPayment, received.PaymentKind);
        Assert.Equal(500m, received.Amount);
        Assert.Equal("USD", received.Currency);
        Assert.Equal("session1", received.Reference);
        Assert.Equal(["b1", "b2"], received.Bookings.Select(booking => booking.ItemId));
        Assert.All(received.Bookings, booking => Assert.Equal(BookingStatus.Confirmed, booking.Status));
    }

    [Fact]
    public async Task ConfirmPaidAsync_ReportsADeposit_WhenTheRestIsOwedLater()
    {
        // Arrange
        _bookings.Add(NewBooking("b1", BookingStatus.Held, total: 500m));

        var service = CreateService();
        var order = NewOrder();

        order.Tenders = [new OrderTender { ProviderKey = BookingsConstants.BalanceTenderKey, Amount = 400m }];

        // Act
        await service.ConfirmPaidAsync(order, TestContext.Current.CancellationToken);

        // Assert
        var received = Assert.Single(_recorder.Received);

        Assert.Equal(BookingPaymentKind.Deposit, received.PaymentKind);
        Assert.Equal(100m, received.Amount);
    }

    [Fact]
    public async Task ReportRefundAsync_ReportsTheRefund_ForTheBookingsThatWereConfirmed()
    {
        // Arrange
        _bookings.Add(NewBooking("paid", BookingStatus.Canceled, total: 300m, confirmed: true));
        _bookings.Add(NewBooking("held", BookingStatus.Held, total: 200m));

        var service = CreateService();

        // Act
        await service.ReportRefundAsync(NewOrder(), new OrderRefund { RefundId = "re_1", Amount = 120m, Currency = "USD", Reason = "Canceled" }, TestContext.Current.CancellationToken);
        await service.ReportRefundAsync(NewOrder(), new OrderRefund { RefundId = "re_2", Amount = 0m, Currency = "USD" }, TestContext.Current.CancellationToken);

        // Assert
        var refunded = Assert.Single(_recorder.Refunded);

        Assert.Null(refunded.PaymentKind);
        Assert.Equal(120m, refunded.Amount);
        Assert.Equal("Canceled", refunded.Reason);
        Assert.Equal("re_1", refunded.Reference);
        Assert.Equal("paid", Assert.Single(refunded.Bookings).ItemId);
    }

    [Fact]
    public async Task ReportRefundAsync_ReportsNothing_WhenNoBookingWasConfirmed()
    {
        // Arrange
        _bookings.Add(NewBooking("held", BookingStatus.Held, total: 200m));

        var service = CreateService();

        // Act
        await service.ReportRefundAsync(NewOrder(), new OrderRefund { RefundId = "re_1", Amount = 50m, Currency = "USD" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(_recorder.Refunded);
    }

    [Fact]
    public async Task ChargeAsync_ReportsAFinalFailureOnce_WhenTheChargeIsRunAgain()
    {
        // Arrange
        _bookings.Add(NewBooking("b1", BookingStatus.Confirmed, total: 500m, confirmed: true));
        _balance = NewBalance();

        var charger = CreateCharger();

        // Act: the balance's invoice is gone, so the charge fails for good, and running it again changes nothing.
        var first = await charger.ChargeAsync(_balance, TestContext.Current.CancellationToken);
        var second = await charger.ChargeAsync(_balance, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((BookingBalanceChargeStatus.NotCharged, BookingBalanceChargeStatus.NotCharged), (first.Status, second.Status));
        Assert.Equal(BookingBalanceStatus.Failed, _balance.Status);

        var failed = Assert.Single(_recorder.Failed);

        Assert.Equal(BookingPaymentKind.Balance, failed.PaymentKind);
        Assert.True(failed.IsFinal);
        Assert.Equal(400m, failed.Amount);
        Assert.Equal("tx1", failed.Reference);
        Assert.Equal(first.Message, failed.Reason);
        Assert.Equal("b1", Assert.Single(failed.Bookings).ItemId);
    }

    [Fact]
    public async Task RecordDeclinedAsync_KeepsTheBalanceScheduledWithItsRetry_AndReportsAFailureThatIsNotFinal()
    {
        // Arrange: the saved card charge service declined the first charge and charges again tomorrow.
        _bookings.Add(NewBooking("b1", BookingStatus.Confirmed, total: 500m, confirmed: true));
        _balance = NewBalance();

        var transaction = NewBalanceTransaction();

        transaction.AutoCharge = new TransactionAutoCharge { Attempts = 1, NextAttemptUtc = _now.AddDays(1), RetryDays = BookingBalanceCharger.RetryDays };

        // Act
        await CreateCharger().RecordDeclinedAsync(transaction, "Insufficient funds", _now.AddDays(1), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((BookingBalanceStatus.Scheduled, 1, "Insufficient funds", _now.AddDays(1)), (_balance.Status, _balance.Attempts, _balance.LastFailure, _balance.NextAttemptUtc));

        var failed = Assert.Single(_recorder.Failed);

        Assert.False(failed.IsFinal);
        Assert.Equal("Insufficient funds", failed.Reason);
    }

    [Fact]
    public async Task ChargeAsync_WhileThePaymentIsBeingProcessed_LeavesTheBalanceScheduled()
    {
        // Arrange: the bank takes days to settle it.
        _bookings.Add(NewBooking("b1", BookingStatus.Confirmed, total: 500m, confirmed: true));
        _balance = NewBalance();
        var transaction = NewBalanceTransaction();
        transaction.TotalAmount = 400m;
        transaction.Status = TransactionStatus.Outstanding;
        transaction.AutoCharge = new TransactionAutoCharge { SourceSessionId = "deposit-session", NextAttemptUtc = _now };
        var charges = new Mock<ISavedPaymentMethodChargeService>();
        charges
            .Setup(service => service.ChargeAsync("tx1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SavedPaymentMethodChargeResult { Transaction = transaction, ChargeStatus = SavedPaymentMethodChargeStatus.Pending });

        // Act
        var result = await CreateCharger(transaction, charges.Object).ChargeAsync(_balance, TestContext.Current.CancellationToken);

        // Assert: nothing is paid until it clears.
        Assert.Equal(new BookingBalanceChargeResult(BookingBalanceChargeStatus.Processing), result);
        Assert.Equal(BookingBalanceStatus.Scheduled, _balance.Status);
        Assert.Empty(_recorder.Failed);
        Assert.Empty(_recorder.Received);
    }

    // Paid from the pay link, waived or canceled, before staff asked or while the charge waited for its turn: the balance is
    // settled, and staff read neither that it was charged nor that it failed.
    [Theory]
    [InlineData("paid", false, BookingBalanceStatus.Paid)]
    [InlineData("paid", true, BookingBalanceStatus.Paid)]
    [InlineData("waived", false, BookingBalanceStatus.Paid)]
    [InlineData("waived", true, BookingBalanceStatus.Paid)]
    [InlineData("canceled", false, BookingBalanceStatus.Canceled)]
    [InlineData("canceled", true, BookingBalanceStatus.Canceled)]
    public async Task ChargeAsync_WhenNothingIsOwedAnyMore_SettlesTheBalance_AndSaysSo(string change, bool isBefore, BookingBalanceStatus expected)
    {
        // Arrange
        _bookings.Add(NewBooking("b1", BookingStatus.Confirmed, total: 500m, confirmed: true));
        _balance = NewBalance();
        _balance.NextAttemptUtc = _now;

        var transaction = NewBalanceTransaction();
        transaction.TotalAmount = 400m;
        transaction.Status = TransactionStatus.Outstanding;
        transaction.AutoCharge = new TransactionAutoCharge { SourceSessionId = "deposit-session", NextAttemptUtc = _now };

        var charges = new Mock<ISavedPaymentMethodChargeService>();
        charges
            .Setup(service => service.ChargeAsync("tx1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                LetGo();

                return new SavedPaymentMethodChargeResult { Transaction = transaction };
            });

        if (isBefore)
        {
            LetGo();
        }

        // Act
        var result = await CreateCharger(transaction, charges.Object).ChargeAsync(_balance, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(new BookingBalanceChargeResult(BookingBalanceChargeStatus.NotOwed, expected == BookingBalanceStatus.Canceled
            ? "The balance was canceled and is no longer owed. Nothing was charged."
            : "The balance is already settled. Nothing more was charged."), result);
        Assert.Equal((expected, (DateTime?)null), (_balance.Status, _balance.NextAttemptUtc));
        Assert.Empty(_recorder.Failed);

        void LetGo()
        {
            transaction.AutoCharge = null;
            transaction.AmountPaid = change == "paid" ? 400m : 0m;
            transaction.AmountAdjusted = change == "waived" ? 400m : 0m;
            transaction.Status = change == "canceled" ? TransactionStatus.Canceled : TransactionStatus.Paid;
        }
    }

    // Canceling a booking cancels its balance and waives what the invoice asks for, which looks paid.
    [Fact]
    public async Task ChargeAsync_WhenTheBookingIsCanceledMeanwhile_LeavesItsBalanceCanceled()
    {
        // Arrange
        _balance = NewBalance();

        var asked = _balance;
        var transaction = NewBalanceTransaction();
        transaction.TotalAmount = 400m;
        transaction.Status = TransactionStatus.Outstanding;
        transaction.AutoCharge = new TransactionAutoCharge { SourceSessionId = "deposit-session", NextAttemptUtc = _now };

        var charges = new Mock<ISavedPaymentMethodChargeService>();
        charges
            .Setup(service => service.ChargeAsync("tx1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                _balance = NewBalance();
                _balance.Status = BookingBalanceStatus.Canceled;
                transaction.AutoCharge = null;
                transaction.AmountAdjusted = 400m;
                transaction.Status = TransactionStatus.Paid;

                return new SavedPaymentMethodChargeResult { Transaction = transaction };
            });

        // Act
        var result = await CreateCharger(transaction, charges.Object).ChargeNowAsync(asked, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((BookingBalanceChargeStatus.NotOwed, "The balance was canceled and is no longer owed. Nothing was charged."), (result.Status, result.Message));
        Assert.Equal(BookingBalanceStatus.Canceled, _balance.Status);
    }

    // The five-minute sweep hands a due balance to the charge service, which refuses one that is paid by then.
    [Fact]
    public async Task AdoptAsync_WhenTheBalanceIsPaidBeforeItsChargeIsScheduled_SettlesIt_AndReportsNoFailure()
    {
        // Arrange
        _bookings.Add(NewBooking("b1", BookingStatus.Confirmed, total: 500m, confirmed: true));
        _balance = NewBalance();

        var transaction = NewBalanceTransaction();
        transaction.TotalAmount = 400m;
        transaction.Status = TransactionStatus.Outstanding;

        var charges = new Mock<ISavedPaymentMethodChargeService>();
        charges
            .Setup(service => service.ScheduleAsync(It.IsAny<SavedPaymentMethodChargeRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                transaction.AmountPaid = 400m;
                transaction.Status = TransactionStatus.Paid;

                return new SavedPaymentMethodChargeResult { Transaction = transaction }.Fail("This transaction has no outstanding balance to charge.");
            });

        // Act
        var changed = await CreateCharger(transaction, charges.Object).AdoptAsync(_balance, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(changed);
        Assert.Equal((BookingBalanceStatus.Paid, (string)null), (_balance.Status, _balance.LastFailure));
        Assert.Empty(_recorder.Failed);
    }

    [Fact]
    public async Task RecordReturnedAsync_MakesAPaidBalanceOwedAgain_AndReportsItOnce()
    {
        // Arrange
        _bookings.Add(NewBooking("b1", BookingStatus.Confirmed, total: 500m, confirmed: true));
        _balance = NewBalance();
        _balance.Status = BookingBalanceStatus.Paid;
        var transaction = NewBalanceTransaction();
        transaction.TotalAmount = 400m;
        transaction.Status = TransactionStatus.Outstanding;
        var charger = CreateCharger();

        // Act
        await charger.RecordReturnedAsync(transaction, "Insufficient funds", TestContext.Current.CancellationToken);
        await charger.RecordReturnedAsync(transaction, "Insufficient funds", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((BookingBalanceStatus.Failed, "Insufficient funds"), (_balance.Status, _balance.LastFailure));

        var failed = Assert.Single(_recorder.Failed);

        Assert.True(failed.IsFinal);
        Assert.Equal("Insufficient funds", failed.Reason);
    }

    [Fact]
    public async Task RecordAbandonedAsync_LeavesTheBalanceToTheBuyer_AndReportsAFinalFailureOnce()
    {
        // Arrange
        _bookings.Add(NewBooking("b1", BookingStatus.Confirmed, total: 500m, confirmed: true));
        _balance = NewBalance();

        var charger = CreateCharger();

        // Act: the last retry was declined; the event raised again changes nothing.
        await charger.RecordAbandonedAsync(NewBalanceTransaction(), "Card expired", TestContext.Current.CancellationToken);
        await charger.RecordAbandonedAsync(NewBalanceTransaction(), "Card expired", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((BookingBalanceStatus.Failed, (DateTime?)null), (_balance.Status, _balance.NextAttemptUtc));

        var failed = Assert.Single(_recorder.Failed);

        Assert.True(failed.IsFinal);
        Assert.Equal("Card expired", failed.Reason);
    }

    [Fact]
    public void NewAutoCharge_ChargesTheDepositsCardOnTheDueDate_ThreeTimesADayApart()
    {
        // Act
        var charge = BookingBalanceCharger.NewAutoCharge("deposit-session", _now);

        // Assert
        Assert.Equal(("deposit-session", (string)null, _now), (charge.SourceSessionId, charge.SavedPaymentMethodId, charge.NextAttemptUtc));
        Assert.Equal([1, 1], charge.RetryDays);
        Assert.Equal(TimeSpan.FromDays(1), charge.GetRetryDelay(2));
        Assert.Null(charge.GetRetryDelay(3));
    }

    [Fact]
    public async Task BalancePaymentHandler_SettlesTheBalance_WhenItsInvoiceIsPaidInFull()
    {
        // Arrange
        _bookings.Add(NewBooking("b1", BookingStatus.Confirmed, total: 500m, confirmed: true));
        _balance = NewBalance();

        var transaction = NewBalanceTransaction();

        transaction.Amount = 400m;
        transaction.TotalAmount = 400m;
        transaction.AmountPaid = 400m;
        transaction.Status = TransactionStatus.Paid;

        // Act
        await CreateBalancePaymentHandler().PaymentRecordedAsync(new TransactionPaymentRecordedContext(transaction, new TransactionEvent { Amount = 400m }), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(BookingBalanceStatus.Paid, _balance.Status);
    }

    [Fact]
    public async Task BalancePaymentHandler_ReportsTheBalancePayment()
    {
        // Arrange
        _bookings.Add(NewBooking("b1", BookingStatus.Confirmed, total: 500m, confirmed: true));
        _balance = NewBalance();

        var handler = CreateBalancePaymentHandler();
        var transaction = NewBalanceTransaction();

        // Act
        await handler.PaymentRecordedAsync(new TransactionPaymentRecordedContext(transaction, new TransactionEvent { Amount = 400m }), TestContext.Current.CancellationToken);

        // Assert
        var received = Assert.Single(_recorder.Received);

        Assert.Equal(BookingPaymentKind.Balance, received.PaymentKind);
        Assert.Equal(400m, received.Amount);
        Assert.Equal("tx1", received.Reference);
        Assert.Equal("b1", Assert.Single(received.Bookings).ItemId);
    }

    [Fact]
    public async Task BalancePaymentHandler_IgnoresOtherTransactions()
    {
        // Arrange
        _bookings.Add(NewBooking("b1", BookingStatus.Confirmed, total: 500m, confirmed: true));
        _balance = NewBalance();

        var handler = CreateBalancePaymentHandler();
        var other = NewBalanceTransaction();

        other.ObligationId = "invoice";

        var unknown = NewBalanceTransaction();

        unknown.ItemId = "tx2";

        // Act
        await handler.PaymentRecordedAsync(new TransactionPaymentRecordedContext(other, new TransactionEvent { Amount = 400m }), TestContext.Current.CancellationToken);
        await handler.PaymentRecordedAsync(new TransactionPaymentRecordedContext(unknown, new TransactionEvent { Amount = 400m }), TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(_recorder.Received);
    }

    [Fact]
    public void WorkflowInput_CarriesTheBookingAndThePayment()
    {
        // Arrange
        var booking = NewBooking("b1", BookingStatus.Confirmed, total: 500m, confirmed: true);
        var context = new BookingPaymentContext
        {
            Bookings = [booking],
            PaymentKind = BookingPaymentKind.Balance,
            Amount = 400m,
            Currency = "USD",
            Reason = "The card was declined.",
            IsFinal = true,
            Reference = "tx1",
        };

        // Act
        var input = BookingPaymentWorkflowHandler.CreateInput(booking, context);

        // Assert
        Assert.Same(booking, input["Booking"]);
        Assert.Equal("b1", input["BookingId"]);
        Assert.Equal("1001", input["OrderNumber"]);
        Assert.Equal("Confirmed", input["Status"]);
        Assert.Equal(400m, input["Amount"]);
        Assert.Equal("USD", input["Currency"]);
        Assert.Equal("Balance", input["PaymentKind"]);
        Assert.Equal("The card was declined.", input["Reason"]);
        Assert.Equal(true, input["IsFinal"]);
        Assert.Equal("tx1", input["PaymentReference"]);
    }

    [Fact]
    public async Task WorkflowHandler_DoesNothing_OutsideAShellScope()
    {
        // Arrange
        var handler = new BookingPaymentWorkflowHandler();
        var context = new BookingPaymentContext { Bookings = [NewBooking("b1", BookingStatus.Confirmed, total: 1m, confirmed: true)] };

        // Act
        var exception = await Record.ExceptionAsync(() => handler.PaymentReceivedAsync(context, TestContext.Current.CancellationToken));

        // Assert
        Assert.Null(exception);
    }

    // A departure on 9 December with its places and what's sold of them.
    private void UseTour(int capacity, int sold)
    {
        _tour = new ContentItem { ContentItemId = "tour", DisplayText = "City tour" };
        _tour.Weld(new BookingPart { Kind = BookingKind.Departure, Capacity = capacity });
        _slots.Add(new BookingSlot { ItemId = "s1", ContentItemId = "tour", SlotKey = "2026-12-09", Capacity = capacity, Sold = sold });
    }

    private static Booking NewBooking(string id, BookingStatus status, decimal total, bool confirmed = false)
        => new()
        {
            ItemId = id,
            OrderId = "order1",
            OrderNumber = "1001",
            ContentItemId = "tour",
            Title = "City tour",
            SlotKeys = ["2026-12-09"],
            Seats = 1,
            Status = status,
            Total = total,
            Currency = "USD",
            StartsUtc = new DateTime(2026, 12, 9, 14, 0, 0, DateTimeKind.Utc),
            ConfirmedUtc = confirmed ? _now.AddDays(-1) : null,
        };

    private static Order NewOrder()
        => new()
        {
            ItemId = "order1",
            OrderNumber = "1001",
            Currency = "USD",
            Subtotal = 500m,
            Total = 500m,
            CheckoutSessionId = "session1",
            CustomerName = "Ada Lovelace",
            CustomerEmail = "ada@example.com",
        };

    private static BookingBalance NewBalance()
        => new()
        {
            ItemId = "balance1",
            OrderId = "order1",
            OrderNumber = "1001",
            TransactionId = "tx1",
            Amount = 400m,
            Currency = "USD",
            DueUtc = _now,
            Status = BookingBalanceStatus.Scheduled,
        };

    private static Transaction NewBalanceTransaction()
        => new()
        {
            ItemId = "tx1",
            Source = BookingsConstants.TransactionSource,
            ObligationId = BookingBalanceTenderProvider.BalanceObligationId,
            ReferenceType = CheckoutReferenceTypes.Order,
            ReferenceId = "order1",
            Currency = "USD",
        };

    private Mock<IBookingStore> CreateBookingStore()
    {
        var bookings = new Mock<IBookingStore>();

        bookings.Setup(store => store.ListByOrderAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string orderId, CancellationToken _) => [.. _bookings.Where(booking => booking.OrderId == orderId)]);
        bookings.Setup(store => store.UpdateAsync(It.IsAny<Booking>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        return bookings;
    }

    private Mock<IBookingBalanceStore> CreateBalanceStore()
    {
        var balances = new Mock<IBookingBalanceStore>();

        balances.Setup(store => store.FindByOrderAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string orderId, CancellationToken _) => _balance?.OrderId == orderId ? _balance : null);
        balances.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(_balance?.ItemId == id ? _balance : null));
        balances.Setup(store => store.UpdateAsync(It.IsAny<BookingBalance>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        return balances;
    }

    private static IClock CreateClock()
    {
        var clock = new Mock<IClock>();

        clock.Setup(c => c.UtcNow).Returns(_now);

        return clock.Object;
    }

    private BookingService CreateService()
    {
        var bookings = CreateBookingStore();
        var clock = CreateClock();
        var locks = new Mock<IDistributedLock>();

        locks.Setup(l => l.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()))
            .ReturnsAsync((new NoopLocker(), true));

        var slots = new Mock<IBookingSlotStore>();

        slots.Setup(store => store.ListAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string contentItemId, IEnumerable<string> keys, CancellationToken _) => [.. _slots.Where(slot => slot.ContentItemId == contentItemId && keys.Contains(slot.SlotKey))]);
        slots.Setup(store => store.UpdateAsync(It.IsAny<BookingSlot>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        var contentManager = new Mock<IContentManager>();

        contentManager.Setup(manager => manager.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()))
            .ReturnsAsync((string id, VersionOptions _) => _tour?.ContentItemId == id ? _tour : null);

        var site = new Mock<ISite>();
        var siteService = new Mock<ISiteService>();

        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        var capacity = new BookingCapacityService(slots.Object, bookings.Object, Mock.Of<ISession>(), locks.Object, siteService.Object, clock, NullLogger<BookingCapacityService>.Instance);
        var emails = new BookingEmailSender(Mock.Of<ICommerceEmailSender>(), siteService.Object, HtmlEncoder.Default, new PassThroughLocalizer<BookingEmailSender>());

        return new BookingService(
            bookings.Object,
            CreateBalanceStore().Object,
            capacity,
            contentManager.Object,
            Mock.Of<IOrderStore>(),
            Mock.Of<IOrderService>(),
            emails,
            clock,
            NullLogger<BookingService>.Instance,
            new PassThroughLocalizer<BookingService>(),
            Mock.Of<IOrderRefunder>(),
            Mock.Of<ITransactionManager>(),
            Mock.Of<ITransactionCommandService>(),
            [_recorder],
            new BookingPricing([], Mock.Of<Microsoft.AspNetCore.Http.IHttpContextAccessor>()));
    }

    private BookingBalanceCharger CreateCharger(Transaction transaction = null, ISavedPaymentMethodChargeService charges = null)
    {
        var transactions = new Mock<ITransactionManager>();

        transactions.Setup(manager => manager.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult(transaction));

        return new BookingBalanceCharger(
            CreateBalanceStore().Object,
            CreateBookingStore().Object,
            transactions.Object,
            new LocalLock(NullLogger<LocalLock>.Instance),
            CreateClock(),
            NullLogger<BookingBalanceCharger>.Instance,
            new PassThroughLocalizer<BookingBalanceCharger>(),
            [_recorder],
            charges ?? Mock.Of<ISavedPaymentMethodChargeService>());
    }

    private BookingBalancePaymentHandler CreateBalancePaymentHandler()
        => new(CreateBalanceStore().Object, CreateBookingStore().Object, [_recorder], NullLogger<BookingBalancePaymentHandler>.Instance);

    private sealed class RecordingPaymentHandler : IBookingPaymentHandler
    {
        public List<BookingPaymentContext> Received { get; } = [];

        public List<BookingPaymentContext> Failed { get; } = [];

        public List<BookingPaymentContext> Refunded { get; } = [];

        public Task PaymentReceivedAsync(BookingPaymentContext context, CancellationToken cancellationToken = default)
        {
            Received.Add(context);

            return Task.CompletedTask;
        }

        public Task PaymentFailedAsync(BookingPaymentContext context, CancellationToken cancellationToken = default)
        {
            Failed.Add(context);

            return Task.CompletedTask;
        }

        public Task RefundedAsync(BookingPaymentContext context, CancellationToken cancellationToken = default)
        {
            Refunded.Add(context);

            return Task.CompletedTask;
        }
    }

    private sealed class NoopLocker : ILocker
    {
        public void Dispose()
        {
        }

        public ValueTask DisposeAsync()
            => ValueTask.CompletedTask;
    }

    private sealed class PassThroughLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name]
            => new(name, name);

        public LocalizedString this[string name, params object[] arguments]
            => new(name, string.Format(System.Globalization.CultureInfo.InvariantCulture, name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
            => [];
    }
}
