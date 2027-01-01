using System.Net;
using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Bookings;
using CrestApps.OrchardCore.Bookings.Controllers;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Locking;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Bookings;

/// <summary>
/// What staff read after <b>Charge the card now</b> on a booking: that the card was charged only when it was.
/// </summary>
public sealed class BookingChargeBalancePageTests
{
    private readonly RecordingNotifier _notifier = new();
    private readonly BookingBalance _balance = new()
    {
        ItemId = "balance-1",
        OrderId = "order-1",
        OrderNumber = "1042",
        TransactionId = "transaction-1",
        Amount = 300m,
        Currency = "USD",
        Status = BookingBalanceStatus.Scheduled,
    };

    private readonly Transaction _transaction = new()
    {
        ItemId = "transaction-1",
        TotalAmount = 300m,
        Currency = "USD",
        Status = TransactionStatus.Outstanding,
        AutoCharge = new TransactionAutoCharge(),
    };

    [Theory]
    [InlineData("charged", NotifyType.Success, "The balance was charged to the card.")]
    [InlineData("processing", NotifyType.Information, "The payment is being processed. The balance is marked as paid when it clears.")]
    [InlineData("declined", NotifyType.Error, "The balance wasn't charged: Insufficient funds.")]
    [InlineData("paid before", NotifyType.Information, "The balance is already settled. Nothing more was charged.")]
    [InlineData("paid meanwhile", NotifyType.Information, "The balance is already settled. Nothing more was charged.")]
    [InlineData("canceled before", NotifyType.Information, "The balance was canceled and is no longer owed. Nothing was charged.")]
    [InlineData("canceled meanwhile", NotifyType.Information, "The balance was canceled and is no longer owed. Nothing was charged.")]
    public async Task ChargeBalance_SaysWhatHappened(string what, NotifyType type, string message)
    {
        // Arrange
        if (what.EndsWith("before", StringComparison.Ordinal))
        {
            LetGo();
        }

        var charges = new Mock<ISavedPaymentMethodChargeService>();
        charges.Setup(service => service.ChargeAsync("transaction-1", It.IsAny<CancellationToken>())).ReturnsAsync(() =>
        {
            var result = new SavedPaymentMethodChargeResult { Transaction = _transaction };

            switch (what)
            {
                case "charged":
                    result.ChargeStatus = SavedPaymentMethodChargeStatus.Succeeded;
                    break;
                case "processing":
                    result.ChargeStatus = SavedPaymentMethodChargeStatus.Pending;
                    break;
                case "declined":
                    result.ChargeStatus = SavedPaymentMethodChargeStatus.Declined;
                    _transaction.AutoCharge.LastFailure = "Insufficient funds.";
                    break;
                default:
                    LetGo();
                    break;
            }

            return result;
        });

        // Act
        var result = await CreateController(charges.Object).ChargeBalance("booking-1");

        // Assert
        Assert.IsType<RedirectToActionResult>(result);

        var entry = Assert.Single(_notifier.Entries);
        using var writer = new StringWriter();
        entry.Message.WriteTo(writer, HtmlEncoder.Default);

        Assert.Equal((type, message), (entry.Type, WebUtility.HtmlDecode(writer.ToString())));

        void LetGo()
        {
            var isPaid = what.StartsWith("paid", StringComparison.Ordinal);

            _transaction.AutoCharge = null;
            _transaction.AmountPaid = isPaid ? 300m : 0m;
            _transaction.Status = isPaid ? TransactionStatus.Paid : TransactionStatus.Canceled;
        }
    }

    private BookingsAdminController CreateController(ISavedPaymentMethodChargeService charges)
    {
        var bookings = new Mock<IBookingStore>();
        bookings.Setup(store => store.FindByIdAsync("booking-1", It.IsAny<CancellationToken>())).ReturnsAsync(new Booking { ItemId = "booking-1", OrderId = "order-1" });
        bookings.Setup(store => store.ListByOrderAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var balances = new Mock<IBookingBalanceStore>();
        balances.Setup(store => store.FindByOrderAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(_balance);
        balances.Setup(store => store.FindByIdAsync("balance-1", It.IsAny<CancellationToken>())).ReturnsAsync(_balance);

        var transactions = new Mock<ITransactionManager>();
        transactions.Setup(manager => manager.FindByIdAsync("transaction-1", It.IsAny<CancellationToken>())).ReturnsAsync(_transaction);

        var charger = new BookingBalanceCharger(
            balances.Object,
            bookings.Object,
            transactions.Object,
            new LocalLock(NullLogger<LocalLock>.Instance),
            Mock.Of<IClock>(),
            NullLogger<BookingBalanceCharger>.Instance,
            new PassThroughStringLocalizer<BookingBalanceCharger>(),
            [],
            charges);

        // The services this page does not use are passed as null.
        return new BookingsAdminController(
            bookings.Object,
            null,
            balances.Object,
            null,
            null,
            charger,
            null,
            null,
            TestSecurity.Granting(BookingsPermissions.ManageBookings),
            _notifier,
            null,
            null,
            new PassThroughHtmlLocalizer<BookingsAdminController>(),
            new PassThroughStringLocalizer<BookingsAdminController>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = TestSecurity.User("admin") } },
            Url = Mock.Of<IUrlHelper>(),
        };
    }
}
