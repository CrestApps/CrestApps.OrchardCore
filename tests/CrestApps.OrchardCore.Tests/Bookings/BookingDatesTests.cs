using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Agent.Indexing;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Bookings;

/// <summary>
/// A bookable product's Dates page adds and changes dates through <see cref="BookingDates"/>. These tests pin what the
/// page did before the code moved there: a bad price and a missing or repeated date are refused on their fields and
/// nothing is saved, a good date is saved with the product's capacity when none is given, and a changed date never goes
/// below what is already held or sold.
/// </summary>
public sealed class BookingDatesTests
{
    private const string PriceError = "Enter the price as a number, such as 1200, or leave it empty for the product's.";

    private static readonly DateTime _now = new(2026, 11, 19, 12, 0, 0, DateTimeKind.Utc);

    private readonly Mock<IBookingSlotStore> _slots = new();

    /// <summary>
    /// A bad price and a missing date are both refused, the price first, each on its field, and nothing is saved.
    /// </summary>
    [Fact]
    public async Task AddAsync_ForABadPriceAndNoDate_RefusesBothOnTheirFields_AndSavesNothing()
    {
        // Act
        var (slot, errors) = await CreateDates().AddAsync(Product(), date: " ", time: null, capacity: 5, price: "free", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(slot);
        Assert.Equal(
            [KeyValuePair.Create(BookingDates.PriceField, PriceError), KeyValuePair.Create(BookingDates.DateField, "Choose the date.")],
            errors);
        _slots.Verify(store => store.CreateAsync(It.IsAny<BookingSlot>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// A price below zero is refused.
    /// </summary>
    [Fact]
    public async Task AddAsync_ForANegativePrice_IsRefused()
    {
        // Act
        var (slot, errors) = await CreateDates().AddAsync(Product(), "2026-12-10", null, null, "-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(slot);
        Assert.Equal([KeyValuePair.Create(BookingDates.PriceField, PriceError)], errors);
    }

    /// <summary>
    /// A date the product has already is refused on the date field, and nothing is saved.
    /// </summary>
    [Fact]
    public async Task AddAsync_ForADateThereAlready_IsRefused_AndSavesNothing()
    {
        // Arrange
        _slots.Setup(store => store.FindAsync("tour", "2026-12-10", It.IsAny<CancellationToken>())).ReturnsAsync(new BookingSlot { SlotKey = "2026-12-10" });

        // Act
        var (slot, errors) = await CreateDates().AddAsync(Product(), "2026-12-10", null, null, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(slot);
        Assert.Equal([KeyValuePair.Create(BookingDates.DateField, "That date is there already. Change it below.")], errors);
        _slots.Verify(store => store.CreateAsync(It.IsAny<BookingSlot>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// A good date is saved with the trimmed day as its key, its start, the capacity and price given, and the time.
    /// </summary>
    [Fact]
    public async Task AddAsync_ForAGoodDate_SavesIt()
    {
        // Act
        var (slot, errors) = await CreateDates().AddAsync(Product(), " 2026-12-10 ", "09:30", 12, " 1,200.50 ", TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(errors);
        Assert.NotNull(slot);
        Assert.False(string.IsNullOrEmpty(slot.ItemId));
        Assert.Equal(("tour", "2026-12-10", 12, 1200.50m, _now), (slot.ContentItemId, slot.SlotKey, slot.Capacity, slot.Price, slot.ModifiedUtc));
        Assert.Equal(BookingSchedule.GetStartUtc("2026-12-10", TimeZoneInfo.Utc), slot.StartsUtc);
        _slots.Verify(store => store.CreateAsync(slot, It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// With no capacity given the date takes the product's; a capacity below zero is zero; an empty price is the
    /// product's own.
    /// </summary>
    [Theory]
    [InlineData(null, 8)]
    [InlineData(-3, 0)]
    public async Task AddAsync_WithoutACapacity_TakesTheProducts(int? capacity, int expected)
    {
        // Act
        var (slot, _) = await CreateDates().AddAsync(Product(), "2026-12-10", null, capacity, "  ", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, slot.Capacity);
        Assert.Null(slot.Price);
    }

    /// <summary>
    /// A time-slot product's date is keyed by its day and time.
    /// </summary>
    [Fact]
    public async Task AddAsync_ForATimeSlotProduct_KeysTheDateByDayAndTime()
    {
        // Act
        var (slot, errors) = await CreateDates().AddAsync(Product(BookingKind.TimeSlot), "2026-12-10", " 09:30 ", null, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(errors);
        Assert.Equal("2026-12-10T09:30", slot.SlotKey);
        Assert.Equal(BookingSchedule.GetStartUtc("2026-12-10T09:30", TimeZoneInfo.Utc), slot.StartsUtc);
    }

    /// <summary>
    /// Checking a date gives the errors adding it would, and saves nothing either way.
    /// </summary>
    [Fact]
    public async Task CheckAddAsync_GivesTheSameErrors_AndSavesNothing()
    {
        // Arrange
        var dates = CreateDates();

        // Act
        var refused = await dates.CheckAddAsync(Product(), null, null, "free", TestContext.Current.CancellationToken);
        var accepted = await dates.CheckAddAsync(Product(), "2026-12-10", null, "100", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([KeyValuePair.Create(BookingDates.PriceField, PriceError), KeyValuePair.Create(BookingDates.DateField, "Choose the date.")], refused);
        Assert.Empty(accepted);
        _slots.Verify(store => store.CreateAsync(It.IsAny<BookingSlot>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// A changed date with a bad price is refused with the price message, and the date is left as it was.
    /// </summary>
    [Fact]
    public async Task UpdateAsync_ForABadPrice_IsRefused_AndLeavesTheDate()
    {
        // Arrange
        var slot = new BookingSlot { Capacity = 10, Price = 50m };

        // Act
        var error = await CreateDates().UpdateAsync(slot, 20, "free", closed: true, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(PriceError, error);
        Assert.Equal((10, 50m, false), (slot.Capacity, slot.Price, slot.Closed));
        _slots.Verify(store => store.UpdateAsync(It.IsAny<BookingSlot>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// A changed date is saved, with its capacity never below what is held or sold and an empty price as the product's.
    /// </summary>
    [Theory]
    [InlineData(20, 20)]
    [InlineData(3, 7)]
    [InlineData(-5, 7)]
    public async Task UpdateAsync_SavesTheDate_KeepingWhatIsBooked(int capacity, int expected)
    {
        // Arrange
        var slot = new BookingSlot { Capacity = 10, Held = 2, Sold = 5, Price = 50m };

        // Act
        var error = await CreateDates().UpdateAsync(slot, capacity, " ", closed: true, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(error);
        Assert.Equal((expected, (decimal?)null, true, _now), (slot.Capacity, slot.Price, slot.Closed, slot.ModifiedUtc));
        _slots.Verify(store => store.UpdateAsync(slot, It.IsAny<CancellationToken>()), Times.Once);
    }

    private BookingDates CreateDates()
    {
        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(_now);

        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(new Mock<ISite>().Object);

        var capacity = new BookingCapacityService(_slots.Object, Mock.Of<IBookingStore>(), Mock.Of<YesSqlSession>(), new FakeDistributedLock(), siteService.Object, clock.Object, NullLogger<BookingCapacityService>.Instance);

        return new BookingDates(_slots.Object, capacity, clock.Object, new PassThroughStringLocalizer<BookingDates>());
    }

    private static ContentItem Product(BookingKind kind = BookingKind.Departure)
    {
        var product = new ContentItem { ContentItemId = "tour", DisplayText = "Coastal hike" };
        product.Alter<BookingPart>(part =>
        {
            part.Kind = kind;
            part.Capacity = 8;
        });

        return product;
    }
}
