using System.Globalization;
using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Bookings;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;
using CrestApps.OrchardCore.Carts.Core.Models;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Transactions;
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
/// A time slot booked to repeat, such as a field every Tuesday at 18:00 for a season: its times are worked out in the site's
/// time zone and keep their time of day across a daylight-saving change, every time is checked before the series is
/// accepted, the series is one order line priced for all of its times, a time that's taken refuses the whole series, and one
/// time or the rest of the series can be canceled.
/// </summary>
public sealed class BookingSeriesTests : IDisposable
{
    // 08:00 on Tuesday 20 October 2026 in New York, the test site's time zone. Daylight saving ends on 1 November 2026.
    private static readonly DateTime _now = new(2026, 10, 20, 12, 0, 0, DateTimeKind.Utc);

    private static readonly TimeZoneInfo _newYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    private readonly List<BookingSlot> _slots = [];
    private readonly List<Booking> _bookings = [];
    private readonly List<decimal> _refunds = [];
    private readonly Mock<IOrderService> _orderService = new();
    private (decimal Refunded, string Error)? _stoppedRefund;
    private readonly List<decimal> _waived = [];
    private readonly Transaction _balanceTransaction = new() { ItemId = "tx1", Currency = "USD" };
    private readonly LocalLock _lock = new(NullLogger<LocalLock>.Instance);
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
    private BookingBalance _balance;
    private Order _order;
    private decimal _paid;
    private PaymentAttempt _paymentInFlight;
    private Func<Task> _whileRefunding;

    // Dates and times read the same on every machine.
    public BookingSeriesTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
    }

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
    }

    [Fact]
    public void ASeries_RepeatsEveryWeek_ForItsNumberOfTimes()
    {
        // Act
        var problem = BookingSchedule.GetSeries("2026-10-27T18:00", BookingSchedule.GetRepeatRule(1, 4, null), 26, out var keys);

        // Assert
        Assert.Null(problem);
        Assert.Equal(["2026-10-27T18:00", "2026-11-03T18:00", "2026-11-10T18:00", "2026-11-17T18:00"], keys);
    }

    [Fact]
    public void ASeries_RepeatsEveryOtherWeek_UpToItsLastDate()
    {
        // Act
        var rule = BookingSchedule.GetRepeatRule(2, null, new DateOnly(2026, 11, 24));
        var problem = BookingSchedule.GetSeries("2026-10-27T18:00", rule, 26, out var keys);

        // Assert: the last date is the last day it can take place on.
        Assert.Equal("FREQ=WEEKLY;INTERVAL=2;UNTIL=20261124", rule);
        Assert.Null(problem);
        Assert.Equal(["2026-10-27T18:00", "2026-11-10T18:00", "2026-11-24T18:00"], keys);
    }

    [Theory]
    [InlineData("FREQ=DAILY;COUNT=3", "rule")]
    [InlineData("FREQ=WEEKLY", "rule")]
    [InlineData("FREQ=WEEKLY;BYDAY=TU,TH;COUNT=4", "rule")]
    [InlineData("FREQ=WEEKLY;UNTIL=20261231T000000Z", "rule")]
    [InlineData("FREQ=WEEKLY;INTERVAL=53;COUNT=2", "rule")]
    [InlineData("FREQ=WEEKLY;COUNT=1", "once")]
    [InlineData("FREQ=WEEKLY;UNTIL=20261030", "once")]
    [InlineData("FREQ=WEEKLY;COUNT=27", "many")]
    public void ASeries_ThatIsntWeeklyOrDoesntFit_IsRefused(string rule, string expected)
    {
        // Act
        var problem = BookingSchedule.GetSeries("2026-10-27T18:00", rule, 26, out var keys);

        // Assert
        Assert.Equal(expected, problem);
        Assert.Empty(keys);
    }

    [Fact]
    public void ASeries_KeepsItsTimeOfDay_WhenDaylightSavingEnds()
    {
        // Act
        BookingSchedule.GetSeries("2026-10-27T18:00", "FREQ=WEEKLY;COUNT=3", 26, out var keys);
        var starts = keys.Select(key => BookingSchedule.GetStartUtc(key, _newYork).Value).ToList();

        // Assert: 18:00 every Tuesday, which is 22:00 UTC before the change and 23:00 UTC after it.
        Assert.All(keys, key => Assert.EndsWith("T18:00", key));
        Assert.Equal(
            [
                new DateTime(2026, 10, 27, 22, 0, 0, DateTimeKind.Utc),
                new DateTime(2026, 11, 3, 23, 0, 0, DateTimeKind.Utc),
                new DateTime(2026, 11, 10, 23, 0, 0, DateTimeKind.Utc),
            ],
            starts);
    }

    [Fact]
    public void ASeriesTime_ThatTheSpringChangeSkips_MovesForwardByTheGap()
    {
        // Act: 02:30 on Sunday 14 March 2027 doesn't happen in New York; clocks go from 02:00 to 03:00.
        BookingSchedule.GetSeries("2027-03-07T02:30", "FREQ=WEEKLY;COUNT=3", 26, out var keys);
        var starts = keys.Select(key => BookingSchedule.GetStartUtc(key, _newYork).Value).ToList();

        // Assert
        Assert.Equal(["2027-03-07T02:30", "2027-03-14T02:30", "2027-03-21T02:30"], keys);
        Assert.Equal(
            [
                new DateTime(2027, 3, 7, 7, 30, 0, DateTimeKind.Utc),
                new DateTime(2027, 3, 14, 7, 30, 0, DateTimeKind.Utc),
                new DateTime(2027, 3, 21, 6, 30, 0, DateTimeKind.Utc),
            ],
            starts);
    }

    [Fact]
    public async Task AddingATimeThatRepeats_KeepsItsRule()
    {
        // Arrange
        var handler = CreateCartHandler();
        var context = Prepare(Field(), new()
        {
            [BookingsConstants.Details.RepeatEvery] = "2",
            [BookingsConstants.Details.RepeatTimes] = "5",
        });

        // Act
        await handler.PrepareAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(context.Problem);
        Assert.Equal("FREQ=WEEKLY;INTERVAL=2;COUNT=5", context.Details[BookingsConstants.Details.Repeat]);
    }

    [Theory]
    [InlineData("1", "27", null, "can repeat up to")]
    [InlineData("1", null, "2027-12-31", "can repeat up to")]
    [InlineData("1", "1", null, "at least twice")]
    [InlineData("1", null, null, "how many times")]
    [InlineData("x", "4", null, "how often")]
    public async Task AddingATimeThatRepeats_IsRefused_WhenTheSeriesDoesntFit(string every, string times, string until, string expected)
    {
        // Arrange
        var handler = CreateCartHandler();
        var posted = new Dictionary<string, string> { [BookingsConstants.Details.RepeatEvery] = every };

        if (times is not null)
        {
            posted[BookingsConstants.Details.RepeatTimes] = times;
        }

        if (until is not null)
        {
            posted[BookingsConstants.Details.RepeatUntil] = until;
        }

        var context = Prepare(Field(), posted);

        // Act
        await handler.PrepareAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(context.Problem);
        Assert.Contains(expected, context.Problem.Value);
        Assert.False(context.Details.ContainsKey(BookingsConstants.Details.Repeat));
    }

    [Fact]
    public async Task AddingATimeThatRepeats_IsRefused_WhenATimeIsTooFarAhead()
    {
        // Arrange: the field can be booked 40 days ahead, up to 29 November; the sixth Tuesday is 1 December.
        var handler = CreateCartHandler();
        var field = Field(part => part.DaysAhead = 40);
        var context = Prepare(field, new()
        {
            [BookingsConstants.Details.RepeatEvery] = "1",
            [BookingsConstants.Details.RepeatTimes] = "6",
        });

        // Act
        await handler.PrepareAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(context.Problem);
        Assert.Contains("40 days ahead", context.Problem.Value);
        Assert.Contains("Tue 1 Dec 2026", context.Problem.Value);
    }

    [Fact]
    public async Task AProductThatDoesntRepeat_RefusesATimeThatRepeats()
    {
        // Arrange
        var handler = CreateCartHandler();
        var context = Prepare(Field(part => part.MaxOccurrences = 0), new()
        {
            [BookingsConstants.Details.RepeatEvery] = "1",
            [BookingsConstants.Details.RepeatTimes] = "4",
        });

        // Act
        await handler.PrepareAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(context.Problem);
        Assert.Contains("can't be booked to repeat", context.Problem.Value);
    }

    [Fact]
    public async Task ASeriesLine_IsPricedForEveryTime_AndNamesTheTimeThatsFull()
    {
        // Arrange: the third Tuesday has its own price; then a booking takes it.
        var handler = CreateCartHandler();
        var field = Field();

        _slots.Add(new BookingSlot { ItemId = "s3", ContentItemId = "field", SlotKey = "2026-11-10T18:00", Capacity = 1, Price = 150m });

        // Act
        var priced = EvaluateSeries(field, "FREQ=WEEKLY;COUNT=4");

        await handler.EvaluateAsync(priced, TestContext.Current.CancellationToken);

        _slots[0].Sold = 1;

        var clashing = EvaluateSeries(field, "FREQ=WEEKLY;COUNT=4");

        await handler.EvaluateAsync(clashing, TestContext.Current.CancellationToken);

        // Assert: three times at the product's 100 and one at 150, and the line says how it repeats.
        Assert.Equal(450m, priced.UnitPrice);
        Assert.Null(priced.Problem);
        Assert.Equal(1, priced.MaxQuantity);
        Assert.Contains(priced.Details, detail => detail.Key == BookingsConstants.Details.Repeat && detail.Value == "Every week, 4 times, until Tue 17 Nov 2026");

        Assert.Equal(0, clashing.MaxQuantity);
        Assert.NotNull(clashing.Problem);
        Assert.Contains("fully booked on Tue 10 Nov 2026", clashing.Problem.Value);
        Assert.DoesNotContain("27 Oct", clashing.Problem.Value);
    }

    [Fact]
    public async Task BookingASeries_MakesABookingForEachTime_WithItsShareOfThePrice()
    {
        // Arrange
        var service = CreateService(Field());

        _slots.Add(new BookingSlot { ItemId = "s2", ContentItemId = "field", SlotKey = "2026-11-03T18:00", Capacity = 1, Price = 200m });
        _order = NewOrder(lineTotal: 500m, repeat: "FREQ=WEEKLY;COUNT=4");

        // Act
        var problem = await service.BookAsync(_order, TestContext.Current.CancellationToken);

        // Assert: one booking a time, all of the same series, each held and priced by its own price.
        Assert.Null(problem);
        Assert.Equal(4, _bookings.Count);
        Assert.Single(_bookings.Select(booking => booking.SeriesId).Distinct());
        Assert.All(_bookings, booking => Assert.Equal(BookingStatus.Held, booking.Status));
        Assert.Equal([1, 2, 3, 4], _bookings.Select(booking => booking.SeriesIndex));
        Assert.All(_bookings, booking => Assert.Equal(4, booking.SeriesCount));
        Assert.All(_bookings, booking => Assert.Equal("FREQ=WEEKLY;COUNT=4", booking.SeriesRule));
        Assert.Equal([100m, 200m, 100m, 100m], _bookings.Select(booking => booking.Total));
        Assert.Equal(500m, _bookings.Sum(booking => booking.Total));

        // 18:00 every Tuesday in New York, on either side of the end of daylight saving.
        Assert.Equal(new DateTime(2026, 10, 27, 22, 0, 0, DateTimeKind.Utc), _bookings[0].StartsUtc);
        Assert.Equal(new DateTime(2026, 11, 3, 23, 0, 0, DateTimeKind.Utc), _bookings[1].StartsUtc);
        Assert.Equal(new DateTime(2026, 11, 3, 23, 30, 0, DateTimeKind.Utc), _bookings[1].EndsUtc);
        Assert.All(_slots, slot => Assert.Equal(1, slot.Held));
    }

    [Fact]
    public async Task BookingASeries_SplitsItsTotal_ByThePriceProvidersPrices()
    {
        // Arrange: a price provider makes the first time free and the third cost twice the product's price.
        var pricing = new BookingPricing([new FreeFirstTimePriceProvider()], Mock.Of<Microsoft.AspNetCore.Http.IHttpContextAccessor>());
        var service = CreateService(Field(), pricing);

        _order = NewOrder(lineTotal: 400m, repeat: "FREQ=WEEKLY;COUNT=4");

        // Act
        var problem = await service.BookAsync(_order, TestContext.Current.CancellationToken);

        // Assert: each booking's share is the price the cart charged for its time.
        Assert.Null(problem);
        Assert.Equal([0m, 100m, 200m, 100m], _bookings.Select(booking => booking.Total));
    }

    [Fact]
    public async Task ASeriesWithATimeThatsTaken_IsRefusedWhole_AndHoldsNothing()
    {
        // Arrange: the third Tuesday is already booked.
        var service = CreateService(Field());

        _slots.Add(new BookingSlot { ItemId = "s3", ContentItemId = "field", SlotKey = "2026-11-10T18:00", Capacity = 1, Sold = 1 });
        _order = NewOrder(lineTotal: 400m, repeat: "FREQ=WEEKLY;COUNT=4");

        // Act
        var problem = await service.BookAsync(_order, TestContext.Current.CancellationToken);

        // Assert: the buyer is told which time, and the times before it were given back.
        Assert.NotNull(problem);
        Assert.Contains("no longer available on", problem);
        Assert.Contains("10 November 2026 18:00", problem);
        Assert.Empty(_bookings);
        Assert.All(_slots, slot => Assert.Equal(0, slot.Held));
    }

    [Fact]
    public async Task CancelingOneTime_CancelsOnlyIt_RefundsItsShare_AndKeepsTheRestOwed()
    {
        // Arrange: four times at 100 each, a quarter paid now and the rest owed later.
        var service = CreateService(Field());

        _order = NewOrder(lineTotal: 400m, repeat: "FREQ=WEEKLY;COUNT=4");
        await service.BookAsync(_order, TestContext.Current.CancellationToken);
        PayWithBalance(paid: 100m, owed: 300m);

        // Act
        var (succeeded, _) = await service.CancelAsync(_bookings[1], refund: null, "Rained out", "admin", TestContext.Current.CancellationToken);

        // Assert: the second time alone, with its share of what was paid, and only its part of the balance let go of.
        Assert.True(succeeded);
        Assert.Equal([BookingStatus.Confirmed, BookingStatus.Canceled, BookingStatus.Confirmed, BookingStatus.Confirmed], _bookings.Select(booking => booking.Status));
        Assert.Equal([25m], _refunds);
        Assert.Equal(25m, _bookings[1].Refunded);
        Assert.Equal([75m], _waived);
        Assert.Equal(BookingBalanceStatus.Scheduled, _balance.Status);
        Assert.Equal(225m, _balance.Amount);
    }

    [Fact]
    public async Task CancelingTheRestOfTheSeries_CancelsThatTimeAndTheLaterOnes_WithOneRefund()
    {
        // Arrange: five times at 100 each, paid in full.
        var service = CreateService(Field());

        _order = NewOrder(lineTotal: 500m, repeat: "FREQ=WEEKLY;COUNT=5");
        await service.BookAsync(_order, TestContext.Current.CancellationToken);
        Pay(500m);

        // Act: from the third time on.
        var rest = await service.ListRestOfSeriesAsync(_bookings[2], TestContext.Current.CancellationToken);
        var quote = await service.QuoteCancellationAsync(rest, TestContext.Current.CancellationToken);
        var (succeeded, _) = await service.CancelRestOfSeriesAsync(_bookings[2], refund: null, "Season ended early", "admin", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(succeeded);
        Assert.Equal(3, rest.Count);
        Assert.Equal(300m, quote.Paid);
        Assert.Equal(300m, quote.Refund);
        Assert.Equal([BookingStatus.Confirmed, BookingStatus.Confirmed, BookingStatus.Canceled, BookingStatus.Canceled, BookingStatus.Canceled], _bookings.Select(booking => booking.Status));
        Assert.Equal([300m], _refunds);
        Assert.Equal([100m, 100m, 100m], _bookings.Skip(2).Select(booking => booking.Refunded));
        Assert.All(_bookings.Skip(2), booking => Assert.Equal("Season ended early", booking.CancelReason));
    }

    [Fact]
    public async Task CancelingTimesOneByOne_RefundsEachTheSameShare()
    {
        // Arrange: four times at 100 each, paid in full.
        var service = CreateService(Field());

        _order = NewOrder(lineTotal: 400m, repeat: "FREQ=WEEKLY;COUNT=4");
        await service.BookAsync(_order, TestContext.Current.CancellationToken);
        Pay(400m);

        // Act: a refund made for one time doesn't shrink the share of the next.
        await service.CancelAsync(_bookings[0], refund: null, null, "admin", TestContext.Current.CancellationToken);
        await service.CancelAsync(_bookings[1], refund: null, null, "admin", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([100m, 100m], _refunds);
    }

    [Theory]
    [InlineData(40, true)]
    [InlineData(0, false)]
    public async Task Canceling_WhenItsRefundStops_SaysWhy(int refunded, bool canceled)
    {
        // Arrange: one time at 100, paid with two cards, and one of them declines its refund.
        var service = CreateService(Field());

        _order = NewOrder(lineTotal: 100m, repeat: null);
        await service.BookAsync(_order, TestContext.Current.CancellationToken);
        Pay(100m);
        _stoppedRefund = (refunded, "The card was declined.");

        // Act
        var (succeeded, errors) = await service.CancelAsync(_bookings[0], refund: null, null, "admin", TestContext.Current.CancellationToken);

        // Assert: nothing back keeps the booking; a part back cancels it with only that part, and staff hear of the rest.
        Assert.Equal(canceled, succeeded);
        Assert.Equal(["The card was declined."], errors);
        Assert.Equal(canceled ? BookingStatus.Canceled : BookingStatus.Confirmed, _bookings[0].Status);
        Assert.Equal(canceled ? refunded : null, _bookings[0].Refunded);
    }

    [Fact]
    public async Task Canceling_NotesIt_OnTheOrderAsItsRefundLeftIt()
    {
        // Arrange: the refund is recorded on the order as it is then, not on the copy the cancellation read before it.
        var service = CreateService(Field());

        _order = NewOrder(lineTotal: 100m, repeat: null);
        await service.BookAsync(_order, TestContext.Current.CancellationToken);
        Pay(100m);

        var refunded = NewOrder(lineTotal: 100m, repeat: null);
        _whileRefunding = () =>
        {
            _order = refunded;

            return Task.CompletedTask;
        };

        // Act
        await service.CancelAsync(_bookings[0], refund: null, null, "admin", TestContext.Current.CancellationToken);

        // Assert: the note saves the order it is given, so an older copy would drop the refund.
        _orderService.Verify(orders => orders.AddNoteAsync(refunded, It.IsAny<string>(), OrderNoteKind.Event, "admin", It.IsAny<CancellationToken>()), Times.Once());
    }

    [Fact]
    public async Task ABooking_IsNotCanceled_WhileAPaymentOfItsBalanceIsBeingProcessed()
    {
        // Arrange: the bank is still settling the charge of the balance.
        var service = CreateService(Field());

        _order = NewOrder(lineTotal: 400m, repeat: "FREQ=WEEKLY;COUNT=4");
        await service.BookAsync(_order, TestContext.Current.CancellationToken);
        PayWithBalance(paid: 100m, owed: 300m);
        _paymentInFlight = new PaymentAttempt { ItemId = "attempt-1" };

        // Act
        var one = await service.CancelAsync(_bookings[1], refund: null, null, "admin", TestContext.Current.CancellationToken);
        var rest = await service.CancelRestOfSeriesAsync(_bookings[0], refund: null, null, "admin", TestContext.Current.CancellationToken);

        // Assert: nothing is given back, waived or canceled, and staff read why.
        Assert.Equal((false, false), (one.Succeeded, rest.Succeeded));
        Assert.Contains("still being processed", Assert.Single(one.Errors), StringComparison.Ordinal);
        Assert.Empty(_refunds);
        Assert.Empty(_waived);
        Assert.All(_bookings, booking => Assert.Equal(BookingStatus.Confirmed, booking.Status));
        Assert.Equal(BookingBalanceStatus.Scheduled, _balance.Status);

        // Act and assert: once it failed, it can be canceled.
        _paymentInFlight = null;
        Assert.True((await service.CancelRestOfSeriesAsync(_bookings[0], refund: null, null, "admin", TestContext.Current.CancellationToken)).Succeeded);
        Assert.Equal([300m], _waived);
    }

    [Fact]
    public async Task AChargeOfTheBalance_CannotStart_WhileItsBookingIsBeingCanceled()
    {
        // Arrange: the balance falls due while the provider gives the deposit back.
        var service = CreateService(Field());

        _order = NewOrder(lineTotal: 400m, repeat: "FREQ=WEEKLY;COUNT=4");
        await service.BookAsync(_order, TestContext.Current.CancellationToken);
        PayWithBalance(paid: 100m, owed: 300m);

        var charged = false;

        _whileRefunding = async () => charged = await TryChargeAsync();

        // Act
        var (succeeded, _) = await service.CancelRestOfSeriesAsync(_bookings[0], refund: null, null, "admin", TestContext.Current.CancellationToken);

        // Assert: it is made neither before nor after, since nothing is owed any more.
        Assert.True(succeeded);
        Assert.False(charged);
        Assert.Equal([100m], _refunds);
        Assert.Equal([300m], _waived);

        // Act and assert: the balance isn't kept from other charges longer than that.
        Assert.True(await TryChargeAsync());

        async Task<bool> TryChargeAsync()
        {
            var (locker, locked) = await _lock.TryAcquireLockAsync(TransactionsConstants.ChargeLockPrefix + _balanceTransaction.ItemId, TimeSpan.FromMilliseconds(50), TimeSpan.FromMinutes(1));

            if (locked)
            {
                await locker.DisposeAsync();
            }

            return locked;
        }
    }

    [Fact]
    public async Task ABooking_IsNotCanceled_WhileAChargeOfItsBalanceIsBeingSent()
    {
        // Arrange: the charge isn't recorded yet, only under way.
        var service = CreateService(Field());

        _order = NewOrder(lineTotal: 400m, repeat: "FREQ=WEEKLY;COUNT=4");
        await service.BookAsync(_order, TestContext.Current.CancellationToken);
        PayWithBalance(paid: 100m, owed: 300m);

        var (locker, _) = await _lock.TryAcquireLockAsync(TransactionsConstants.ChargeLockPrefix + _balanceTransaction.ItemId, TimeSpan.FromMilliseconds(50), TimeSpan.FromMinutes(1));

        // Act
        var (succeeded, errors) = await service.CancelRestOfSeriesAsync(_bookings[0], refund: null, null, "admin", TestContext.Current.CancellationToken);
        await locker.DisposeAsync();

        // Assert
        Assert.False(succeeded);
        Assert.Contains("Try again in a moment", Assert.Single(errors), StringComparison.Ordinal);
        Assert.Empty(_refunds);
        Assert.Empty(_waived);
    }

    private static ContentItem Field(Action<BookingPart> configure = null)
    {
        var item = new ContentItem { ContentItemId = "field", DisplayText = "Field 1" };
        var part = new BookingPart
        {
            Kind = BookingKind.TimeSlot,
            Capacity = 1,
            SlotMinutes = 30,
            DaysAhead = 365,
            MaxOccurrences = 26,
            Hours = [new BookingOpeningHours { Day = DayOfWeek.Tuesday, Opens = "17:00", Closes = "21:00" }],
        };

        configure?.Invoke(part);
        item.Weld(part);
        item.Weld(new ProductPart { Price = 100m, Currency = "USD" });

        return item;
    }

    private static CartLinePrepareContext Prepare(ContentItem item, Dictionary<string, string> repeat)
    {
        var posted = new Dictionary<string, string>(repeat) { [BookingsConstants.Details.Date] = "2026-10-27T18:00" };

        return new CartLinePrepareContext
        {
            ContentItem = item,
            Title = item.DisplayText,
            Quantity = 1,
            PostedDetails = posted,
        };
    }

    private static CartLineEvaluateContext EvaluateSeries(ContentItem item, string repeat)
        => new()
        {
            ContentItem = item,
            Title = item.DisplayText,
            Quantity = 1,
            UnitPrice = 100m,
            MaxQuantity = 99,
            CartId = "cart1",
            Line = new CartLine
            {
                ContentItemId = item.ContentItemId,
                Quantity = 1,
                Details = new Dictionary<string, string>
                {
                    [BookingsConstants.Details.Date] = "2026-10-27T18:00",
                    [BookingsConstants.Details.Repeat] = repeat,
                },
            },
        };

    private static Order NewOrder(decimal lineTotal, string repeat)
        => new()
        {
            ItemId = "order1",
            OrderNumber = "1001",
            CartId = "cart1",
            Currency = "USD",
            Subtotal = lineTotal,
            Total = lineTotal,
            CustomerName = "Coach Kim",
            CustomerEmail = "coach@example.com",
            Lines =
            [
                new OrderLine
                {
                    LineId = "line1",
                    ContentItemId = "field",
                    Title = "Field 1",
                    Quantity = 1,
                    UnitPrice = lineTotal,
                    LineTotal = lineTotal,
                    Details = new Dictionary<string, string>
                    {
                        [BookingsConstants.Details.Date] = "2026-10-27T18:00",
                        [BookingsConstants.Details.Repeat] = repeat,
                    },
                },
            ],
        };

    // The order is paid in full: every booking is confirmed.
    private void Pay(decimal amount)
    {
        _order.Status = OrderStatus.Paid;
        _paid = amount;

        foreach (var booking in _bookings)
        {
            booking.Status = BookingStatus.Confirmed;
        }
    }

    // The order is paid by deposit: the rest is owed on the ledger, and charged later.
    private void PayWithBalance(decimal paid, decimal owed)
    {
        Pay(paid + owed);
        _order.Tenders = [new OrderTender { ProviderKey = BookingsConstants.BalanceTenderKey, Amount = owed }];
        _balanceTransaction.TotalAmount = owed;
        _balance = new BookingBalance
        {
            ItemId = "balance1",
            OrderId = "order1",
            TransactionId = _balanceTransaction.ItemId,
            Amount = owed,
            Currency = "USD",
            DueUtc = _now.AddDays(3),
            Status = BookingBalanceStatus.Scheduled,
        };
    }

    private BookingCartLineHandler CreateCartHandler()
        => new(CreateCapacity(), new BookingPricing([], Mock.Of<Microsoft.AspNetCore.Http.IHttpContextAccessor>()), new PassThroughLocalizer<BookingCartLineHandler>());

    private BookingCapacityService CreateCapacity()
    {
        var slots = new Mock<IBookingSlotStore>();

        slots.Setup(store => store.ListAsync(It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string contentItemId, IEnumerable<string> keys, CancellationToken _) => [.. _slots.Where(slot => slot.ContentItemId == contentItemId && keys.Contains(slot.SlotKey))]);
        slots.Setup(store => store.CreateAsync(It.IsAny<BookingSlot>(), It.IsAny<CancellationToken>()))
            .Callback((BookingSlot slot, CancellationToken _) => _slots.Add(slot))
            .Returns(ValueTask.CompletedTask);
        slots.Setup(store => store.UpdateAsync(It.IsAny<BookingSlot>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        var locks = new Mock<IDistributedLock>();

        locks.Setup(l => l.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()))
            .ReturnsAsync((new NoopLocker(), true));

        var site = new Mock<ISite>();

        site.SetupGet(settings => settings.TimeZoneId).Returns("America/New_York");

        var siteService = new Mock<ISiteService>();

        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        return new BookingCapacityService(slots.Object, CreateBookingStore().Object, Mock.Of<ISession>(), locks.Object, siteService.Object, CreateClock(), NullLogger<BookingCapacityService>.Instance);
    }

    private Mock<IBookingStore> CreateBookingStore()
    {
        var bookings = new Mock<IBookingStore>();

        bookings.Setup(store => store.ListByOrderAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string orderId, CancellationToken _) => [.. _bookings.Where(booking => booking.OrderId == orderId)]);
        bookings.Setup(store => store.ListHeldByCartAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string cartId, string contentItemId, CancellationToken _) => [.. _bookings.Where(booking => booking.CartId == cartId && booking.ContentItemId == contentItemId && booking.Status is BookingStatus.Held or BookingStatus.Requested)]);
        bookings.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(_bookings.FirstOrDefault(booking => booking.ItemId == id)));
        bookings.Setup(store => store.CreateAsync(It.IsAny<Booking>(), It.IsAny<CancellationToken>()))
            .Callback((Booking booking, CancellationToken _) => _bookings.Add(booking))
            .Returns(ValueTask.CompletedTask);
        bookings.Setup(store => store.UpdateAsync(It.IsAny<Booking>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        return bookings;
    }

    private static IClock CreateClock()
    {
        var clock = new Mock<IClock>();

        clock.Setup(c => c.UtcNow).Returns(_now);

        return clock.Object;
    }

    private BookingService CreateService(ContentItem product, BookingPricing pricing = null)
    {
        var contentManager = new Mock<IContentManager>();

        contentManager.Setup(manager => manager.GetAsync(product.ContentItemId, It.IsAny<VersionOptions>()))
            .ReturnsAsync(product);

        var orders = new Mock<IOrderStore>();

        orders.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(_order?.ItemId == id ? _order : null));

        // What can be refunded is what was paid, the balance's tender included, less what was refunded already.
        var refunder = new Mock<IOrderRefunder>();

        refunder.Setup(service => service.GetMoneyAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Order order, CancellationToken _) => (Math.Max(0m, _paid - order.RefundedAmount), 0m));
        refunder.Setup(service => service.RefundAsync(It.IsAny<Order>(), It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async (Order order, decimal amount, string reason, string _, CancellationToken _) =>
            {
                if (_stoppedRefund is { } stopped)
                {
                    return (stopped.Refunded, (IReadOnlyList<string>)[stopped.Error]);
                }

                if (_whileRefunding is not null)
                {
                    await _whileRefunding();
                }

                _refunds.Add(amount);
                order.Refunds.Add(new OrderRefund { Amount = amount, Currency = order.Currency, Reason = reason, CreatedUtc = _now });

                return (amount, (IReadOnlyList<string>)[]);
            });

        var balances = new Mock<IBookingBalanceStore>();

        balances.Setup(store => store.FindByOrderAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string orderId, CancellationToken _) => _balance?.OrderId == orderId ? _balance : null);
        balances.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(_balance?.ItemId == id ? _balance : null));
        balances.Setup(store => store.UpdateAsync(It.IsAny<BookingBalance>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        var transactions = new Mock<ITransactionManager>();

        transactions.Setup(manager => manager.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(id == _balanceTransaction.ItemId && _balance is not null ? _balanceTransaction : null));

        var commands = new Mock<ITransactionCommandService>();

        commands.Setup(service => service.AdjustAsync(It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<TransactionAdjustmentKind>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, decimal amount, TransactionAdjustmentKind _, string _, CancellationToken _) =>
            {
                _waived.Add(amount);
                _balanceTransaction.AmountAdjusted += amount;

                return new TransactionCommandResult { Transaction = _balanceTransaction };
            });

        var inFlight = new Mock<IPaymentsInFlight>();

        inFlight.Setup(payments => payments.FindAsync(_balanceTransaction.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(() => _paymentInFlight);

        var site = new Mock<ISite>();

        site.SetupGet(settings => settings.TimeZoneId).Returns("America/New_York");

        var siteService = new Mock<ISiteService>();

        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        var emails = new BookingEmailSender(Mock.Of<ICommerceEmailSender>(), siteService.Object, HtmlEncoder.Default, new PassThroughLocalizer<BookingEmailSender>());

        return new BookingService(
            CreateBookingStore().Object,
            balances.Object,
            CreateCapacity(),
            contentManager.Object,
            orders.Object,
            _orderService.Object,
            emails,
            CreateClock(),
            NullLogger<BookingService>.Instance,
            new PassThroughLocalizer<BookingService>(),
            refunder.Object,
            transactions.Object,
            commands.Object,
            [],
            pricing ?? new BookingPricing([], Mock.Of<Microsoft.AspNetCore.Http.IHttpContextAccessor>()),
            inFlight.Object,
            _lock);
    }

    private sealed class FreeFirstTimePriceProvider : IBookingPriceProvider
    {
        public Task PriceAsync(BookingPriceContext context, CancellationToken cancellationToken = default)
        {
            context.Price = context.Index switch
            {
                0 => 0m,
                2 => context.DefaultPrice * 2m,
                _ => context.Price,
            };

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
