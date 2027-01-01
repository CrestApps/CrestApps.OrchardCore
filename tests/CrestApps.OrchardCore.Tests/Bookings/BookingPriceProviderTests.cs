using System.Security.Claims;
using CrestApps.OrchardCore.Bookings;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;
using CrestApps.OrchardCore.Carts.Core.Models;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Http;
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
/// The price of a booking's date, night or time goes through every booking price provider in order, so a store can charge
/// more at peak hours or less for members. Without one, a date costs its own price, a weekend night the weekend price, and
/// anything else the product's price.
/// </summary>
public sealed class BookingPriceProviderTests
{
    private readonly List<BookingSlot> _slots = [];

    [Fact]
    public async Task Providers_RunLowestOrderFirst_EachSeeingThePriceTheOnesBeforeLeft()
    {
        // Arrange: registered out of order; two share an order and keep the order they were registered in.
        var seen = new List<(string Name, decimal Price)>();
        var pricing = new BookingPricing(
            [
                new TestPriceProvider("last", 20, context => context.Price += 10m, seen),
                new TestPriceProvider("double", 10, context => context.Price *= 2m, seen),
                new TestPriceProvider("watch", 10, _ => { }, seen),
            ],
            Mock.Of<IHttpContextAccessor>());

        // Act
        var prices = await pricing.GetPricesAsync(new BookingPriceRequest
        {
            Part = new BookingPart { Kind = BookingKind.TimeSlot },
            SlotKeys = ["2026-10-27T18:00"],
            Currency = "USD",
            ProductPrice = 100m,
        }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([("double", 100m), ("watch", 200m), ("last", 200m)], seen);
        Assert.Equal([210m], prices);
    }

    /// <summary>
    /// A stay without a weekend night can be sold in a currency the weekend price has no exchange rate for.
    /// </summary>
    [Theory]
    [InlineData(new[] { "2026-12-08", "2026-12-09" }, new int[0])]
    [InlineData(new[] { "2026-12-10", "2026-12-12" }, new[] { 90 })]
    [InlineData(new[] { "2026-12-10", "2026-12-11" }, new[] { 90, 140 })]
    public async Task OnlyThePricesOfTheNightsBooked_AreConverted(string[] nights, int[] expected)
    {
        // Arrange: Thursday the 10th has its own price, and Saturday the 12th is free. Friday the 11th costs the weekend price.
        var converted = new List<decimal>();

        // Act
        await new BookingPricing([], Mock.Of<IHttpContextAccessor>()).GetPricesAsync(new BookingPriceRequest
        {
            Part = new BookingPart { Kind = BookingKind.Nightly, WeekendPrice = 140m },
            SlotKeys = nights,
            Slots = [new BookingSlot { SlotKey = "2026-12-10", Price = 90m }, new BookingSlot { SlotKey = "2026-12-12", Price = 0m }],
            Currency = "EUR",
            ProductPrice = 100m,
            Convert = (amount, _) =>
            {
                converted.Add(amount);

                return Task.FromResult(amount);
            },
        }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected.Select(amount => (decimal)amount), converted.Order());
    }

    [Fact]
    public async Task ALine_ThatNoProviderChanges_CostsItsOwnWeekendOrProductPrices()
    {
        // Arrange: Thursday night has its own price, Friday and Saturday nights cost the weekend price, Sunday the product's.
        // The provider deals only with another product.
        var handler = CreateHandler(new TestPriceProvider("other", 0, context =>
        {
            if (context.ContentItem.ContentItemId == "another")
            {
                context.Price = 1m;
            }
        }));
        var cabin = new ContentItem { ContentItemId = "cabin", DisplayText = "Cabin" };

        cabin.Weld(new BookingPart { Kind = BookingKind.Nightly, Capacity = 2, WeekendPrice = 140m });
        _slots.Add(new BookingSlot { ItemId = "s1", ContentItemId = "cabin", SlotKey = "2026-12-10", Capacity = 2, Price = 90m });

        var context = Evaluate(cabin, "2026-12-10", "2026-12-14");

        // Act
        await handler.EvaluateAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(context.Problem);
        Assert.Equal(90m + 140m + 140m + 100m, context.UnitPrice);
    }

    [Fact]
    public async Task APeakHourProvider_ChangesTheTimesPrice_InTheCart()
    {
        // Arrange: times from 18:00 cost half as much again.
        var handler = CreateHandler(new TestPriceProvider("peak", 0, context =>
        {
            if (context.LocalStart.Hour >= 18)
            {
                context.Price = context.DefaultPrice * 1.5m;
            }
        }));
        var field = Field();

        var peak = Evaluate(field, "2026-10-27T18:00");
        var offPeak = Evaluate(field, "2026-10-27T17:00");

        // Act
        await handler.EvaluateAsync(peak, TestContext.Current.CancellationToken);
        await handler.EvaluateAsync(offPeak, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(150m, peak.UnitPrice);
        Assert.Equal(100m, offPeak.UnitPrice);
    }

    [Fact]
    public async Task AProvider_PricesEachTimeOfASeries_ForTheBuyer()
    {
        // Arrange: members pay a rate of 40 kept in the store's currency, and their first time of a series is free.
        var member = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Member")], "Test")),
        };
        var handler = CreateHandler(
            new TestPriceProvider("members", 0, async context =>
            {
                if (context.User?.IsInRole("Member") == true)
                {
                    context.Price = context.Index == 0 ? 0m : await context.ConvertAsync(40m);
                }
            }),
            Mock.Of<IHttpContextAccessor>(accessor => accessor.HttpContext == member));

        // The line is in euros, at two to the dollar.
        var context = Evaluate(Field(), "2026-10-27T18:00", repeat: "FREQ=WEEKLY;COUNT=4", convert: (amount, _) => Task.FromResult(amount * 2m), unitPrice: 200m);

        // Act
        await handler.EvaluateAsync(context, TestContext.Current.CancellationToken);

        // Assert: the first time free, then three at 80 euros.
        Assert.Null(context.Problem);
        Assert.Equal(240m, context.UnitPrice);
    }

    [Fact]
    public async Task APriceBelowZero_IsTakenAsFree()
    {
        // Arrange
        var pricing = new BookingPricing([new TestPriceProvider("discount", 0, context => context.Price -= 500m)], Mock.Of<IHttpContextAccessor>());

        // Act
        var prices = await pricing.GetPricesAsync(new BookingPriceRequest
        {
            Part = new BookingPart { Kind = BookingKind.Departure },
            SlotKeys = ["2026-12-09"],
            Slots = [new BookingSlot { SlotKey = "2026-12-09", Price = 300m }],
            ProductPrice = 100m,
        }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([0m], prices);
    }

    private BookingCartLineHandler CreateHandler(IBookingPriceProvider provider, IHttpContextAccessor httpContextAccessor = null)
        => new(CreateCapacity(), new BookingPricing([provider], httpContextAccessor ?? Mock.Of<IHttpContextAccessor>()), new PassThroughStringLocalizer<BookingCartLineHandler>());

    private static ContentItem Field()
    {
        var item = new ContentItem { ContentItemId = "field", DisplayText = "Field 1" };

        item.Weld(new BookingPart
        {
            Kind = BookingKind.TimeSlot,
            Capacity = 1,
            SlotMinutes = 60,
            DaysAhead = 365,
            MaxOccurrences = 26,
            Hours = [new BookingOpeningHours { Day = DayOfWeek.Tuesday, Opens = "17:00", Closes = "21:00" }],
        });
        item.Weld(new ProductPart { Price = 100m, Currency = "USD" });

        return item;
    }

    private static CartLineEvaluateContext Evaluate(ContentItem item, string date, string end = null, string repeat = null, Func<decimal, CancellationToken, Task<decimal>> convert = null, decimal unitPrice = 100m)
    {
        var details = new Dictionary<string, string> { [BookingsConstants.Details.Date] = date };

        if (end is not null)
        {
            details[BookingsConstants.Details.End] = end;
        }

        if (repeat is not null)
        {
            details[BookingsConstants.Details.Repeat] = repeat;
        }

        return new CartLineEvaluateContext(convert)
        {
            ContentItem = item,
            Title = item.DisplayText,
            Quantity = 1,
            UnitPrice = unitPrice,
            MaxQuantity = 99,
            CartId = "cart1",
            Line = new CartLine { ContentItemId = item.ContentItemId, Quantity = 1, Details = details },
        };
    }

    private BookingCapacityService CreateCapacity()
    {
        var slots = new Mock<IBookingSlotStore>();

        slots.Setup(store => store.ListAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string contentItemId, IEnumerable<string> keys, CancellationToken _) => [.. _slots.Where(slot => slot.ContentItemId == contentItemId && keys.Contains(slot.SlotKey))]);

        var bookings = new Mock<IBookingStore>();

        bookings.Setup(store => store.ListHeldByCartAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var site = new Mock<ISite>();

        site.SetupGet(settings => settings.TimeZoneId).Returns("America/New_York");

        var siteService = new Mock<ISiteService>();

        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        var clock = new Mock<IClock>();

        clock.Setup(c => c.UtcNow).Returns(new DateTime(2026, 10, 20, 12, 0, 0, DateTimeKind.Utc));

        var locks = new Mock<IDistributedLock>();

        locks.Setup(l => l.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()))
            .ReturnsAsync((Mock.Of<ILocker>(), true));

        return new BookingCapacityService(slots.Object, bookings.Object, Mock.Of<ISession>(), locks.Object, siteService.Object, clock.Object, NullLogger<BookingCapacityService>.Instance);
    }

    private sealed class TestPriceProvider : IBookingPriceProvider
    {
        private readonly string _name;
        private readonly Func<BookingPriceContext, Task> _price;
        private readonly List<(string Name, decimal Price)> _seen;

        public TestPriceProvider(string name, int order, Action<BookingPriceContext> price, List<(string Name, decimal Price)> seen = null)
            : this(name, order, context =>
            {
                price(context);

                return Task.CompletedTask;
            }, seen)
        {
        }

        public TestPriceProvider(string name, int order, Func<BookingPriceContext, Task> price, List<(string Name, decimal Price)> seen = null)
        {
            _name = name;
            Order = order;
            _price = price;
            _seen = seen;
        }

        public int Order { get; }

        public Task PriceAsync(BookingPriceContext context, CancellationToken cancellationToken = default)
        {
            _seen?.Add((_name, context.Price));

            return _price(context);
        }
    }
}
