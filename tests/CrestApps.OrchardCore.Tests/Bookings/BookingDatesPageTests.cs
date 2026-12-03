using CrestApps.OrchardCore.Bookings;
using CrestApps.OrchardCore.Bookings.Controllers;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;
using CrestApps.OrchardCore.Bookings.ViewModels;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Agent.Indexing;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Bookings;

/// <summary>
/// The Dates page of a bookable product saves a new date only when its form bound: a field that did not bind, such as a
/// capacity too big for a number, shows the form again and saves nothing, and so does a date its own rules refuse.
/// </summary>
public sealed class BookingDatesPageTests
{
    private static readonly DateTime _now = new(2026, 11, 19, 12, 0, 0, DateTimeKind.Utc);

    private readonly List<BookingSlot> _existing = [];
    private readonly Mock<IBookingSlotStore> _slots = new();
    private readonly RecordingNotifier _notifier = new();

    public BookingDatesPageTests()
    {
        _slots.Setup(store => store.ListAsync(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => [.. _existing]);
    }

    [Fact]
    public async Task DatesPost_WhenAFieldDidNotBind_ShowsTheFormAgain_AndSavesNoDate()
    {
        // Arrange
        var controller = CreateController();
        controller.ModelState.AddModelError(nameof(BookingDatesViewModel.NewCapacity), "The value '99999999999' is not valid.");

        // Act
        var result = await controller.DatesPost("tour", new BookingDatesViewModel { NewDate = "2026-12-10" });

        // Assert
        Assert.IsType<ViewResult>(result);
        Assert.Empty(_notifier.Entries);
        _slots.Verify(store => store.CreateAsync(It.IsAny<BookingSlot>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// A field that did not bind still shows the date's own errors with it, as the page did before the date's rules
    /// moved to <see cref="BookingDates"/>, and saves nothing.
    /// </summary>
    [Fact]
    public async Task DatesPost_WhenAFieldDidNotBind_StillShowsTheDatesOwnErrors_AndSavesNoDate()
    {
        // Arrange
        var controller = CreateController();
        controller.ModelState.AddModelError(nameof(BookingDatesViewModel.NewCapacity), "The value '99999999999' is not valid.");

        // Act
        var result = await controller.DatesPost("tour", new BookingDatesViewModel { NewPrice = "free" });

        // Assert
        Assert.IsType<ViewResult>(result);
        Assert.True(controller.ModelState.ContainsKey(nameof(BookingDatesViewModel.NewCapacity)));
        Assert.True(controller.ModelState.ContainsKey(BookingDates.DateField));
        Assert.True(controller.ModelState.ContainsKey(BookingDates.PriceField));
        _slots.Verify(store => store.CreateAsync(It.IsAny<BookingSlot>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DatesPost_WhenTheFormBound_AddsTheDate()
    {
        // Arrange
        var controller = CreateController();

        // Act
        var result = await controller.DatesPost("tour", new BookingDatesViewModel { NewDate = "2026-12-10", NewCapacity = 12 });

        // Assert
        Assert.IsType<RedirectToActionResult>(result);
        Assert.Single(_notifier.Entries);
        _slots.Verify(store => store.CreateAsync(It.Is<BookingSlot>(slot => slot.SlotKey == "2026-12-10" && slot.Capacity == 12), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DatesPost_WhenTheDateIsRefused_ShowsItsErrors_AndSavesNoDate()
    {
        // Arrange
        var controller = CreateController();

        // Act
        var result = await controller.DatesPost("tour", new BookingDatesViewModel { NewPrice = "free" });

        // Assert
        Assert.IsType<ViewResult>(result);
        Assert.True(controller.ModelState.ContainsKey(BookingDates.DateField));
        Assert.True(controller.ModelState.ContainsKey(BookingDates.PriceField));
        _slots.Verify(store => store.CreateAsync(It.IsAny<BookingSlot>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private BookingsAdminController CreateController()
    {
        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(_now);

        var site = new Mock<ISite>();
        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        var product = new ContentItem { ContentItemId = "tour", DisplayText = "Coastal hike" };
        product.Alter<BookingPart>(part => part.Capacity = 8);

        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetAsync("tour", It.IsAny<VersionOptions>())).ReturnsAsync(product);

        var bookings = Mock.Of<IBookingStore>();
        var capacity = new BookingCapacityService(_slots.Object, bookings, Mock.Of<YesSqlSession>(), new FakeDistributedLock(), siteService.Object, clock.Object, NullLogger<BookingCapacityService>.Instance);
        var dates = new BookingDates(_slots.Object, capacity, clock.Object, new PassThroughStringLocalizer<BookingDates>());

        // The services the Dates page does not use are passed as null.
        return new BookingsAdminController(
            bookings,
            _slots.Object,
            Mock.Of<IBookingBalanceStore>(),
            null,
            capacity,
            null,
            dates,
            contentManager.Object,
            TestSecurity.Granting(BookingsPermissions.ManageBookings),
            _notifier,
            null,
            clock.Object,
            new EchoHtmlLocalizer<BookingsAdminController>(),
            new PassThroughStringLocalizer<BookingsAdminController>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = TestSecurity.User("admin") } },
            Url = Mock.Of<IUrlHelper>(),
        };
    }
}
