using System.Collections.Concurrent;
using CrestApps.OrchardCore.Bookings;
using CrestApps.OrchardCore.Bookings.Calendar;
using CrestApps.OrchardCore.Bookings.Indexes;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Workforce;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Localization;
using YesSql;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Bookings;

/// <summary>
/// A time slot whose product reserves a resource calendar, such as a field, is a calendar event that invites the resource,
/// made when the time is held under the resource calendar's lock: the calendar's overlap check refuses a booking of a
/// resource that is already taken, by another product's booking or by an event added in the calendar, on a real SQLite store.
/// </summary>
public sealed class BookingResourceReservationTests
{
    // 10:00 and 11:00 in New York, the test site's time zone.
    private const string TenOClock = "2026-11-10T10:00";
    private const string ElevenOClock = "2026-11-10T11:00";

    private static readonly DateTime _tenUtc = new(2026, 11, 10, 15, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task AHold_ReservesTheResource_AndAnotherProductCantTakeItThen()
    {
        // Arrange: two products share one field.
        await using var harness = await CreateAsync();
        var field = await harness.CreateCalendarAsync(CalendarTestHarness.Room, "Field 1");
        var rental = Part(field.ItemId);
        var practice = Part(field.ItemId, capacity: 3);
        var first = NewBooking("rental", field.ItemId, TenOClock, "cart1");
        var second = NewBooking("practice", field.ItemId, TenOClock, "cart2");
        var later = NewBooking("practice", field.ItemId, ElevenOClock, "cart2");

        // Act
        var firstHeld = await HoldAsync(harness, first, rental);
        var secondHeld = await HoldAsync(harness, second, practice);
        var laterHeld = await HoldAsync(harness, later, practice);

        // Assert
        Assert.True(firstHeld);
        Assert.False(secondHeld);
        Assert.True(laterHeld);

        var reserved = await FindEventAsync(harness, first.ItemId);

        Assert.NotNull(reserved);
        Assert.Equal(CalendarEventStatus.Tentative, reserved.Status);
        Assert.Equal(_tenUtc, reserved.StartUtc);
        Assert.Equal(_tenUtc.AddHours(1), reserved.EndUtc);
        Assert.Contains(reserved.Attendees, attendee => attendee.ResourceCalendarId == field.ItemId && attendee.Role == CalendarAttendeeRole.Resource && attendee.Name == "Field 1");

        // The refused booking held nothing: no event, and no place taken on the practice's 10:00.
        Assert.Null(await FindEventAsync(harness, second.ItemId));
        Assert.Null(await harness.RunAsync(services => services.GetRequiredService<IBookingSlotStore>().FindAsync("practice", TenOClock), commit: false));
    }

    [Fact]
    public async Task AFullResource_ShowsTheTimeAsFull_ButTheCartsOwnHoldStaysItsOwn()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var field = await harness.CreateCalendarAsync(CalendarTestHarness.Room, "Field 1");
        var rental = Part(field.ItemId);
        var practice = Part(field.ItemId, capacity: 3);

        Assert.True(await HoldAsync(harness, NewBooking("rental", field.ItemId, TenOClock, "cart1"), rental));

        // Act
        var practiceAtTen = await RemainingAsync(harness, "practice", practice, TenOClock, "cart2");
        var practiceAtEleven = await RemainingAsync(harness, "practice", practice, ElevenOClock, "cart2");
        var ownAtTen = await RemainingAsync(harness, "rental", rental, TenOClock, "cart1");
        var otherCartAtTen = await RemainingAsync(harness, "rental", rental, TenOClock, "cart3");

        // Assert
        Assert.Equal(0, practiceAtTen);
        Assert.Equal(3, practiceAtEleven);
        Assert.Equal(1, ownAtTen);
        Assert.Equal(0, otherCartAtTen);
    }

    [Fact]
    public async Task AResourceForTwo_TakesTwoBookingsAtOnce_AndRefusesTheThird()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var court = await harness.CreateCalendarAsync(CalendarTestHarness.Room, "Courts", calendar => calendar.Capacity = 2);
        var lesson = Part(court.ItemId, capacity: 5);

        // Act
        var results = new List<bool>();

        foreach (var cart in new[] { "cart1", "cart2", "cart3" })
        {
            results.Add(await HoldAsync(harness, NewBooking("lesson", court.ItemId, TenOClock, cart), lesson));
        }

        // Assert
        Assert.Equal(new[] { true, true, false }, results);
        Assert.Equal(0, await RemainingAsync(harness, "lesson", lesson, TenOClock, "cart4"));
    }

    [Fact]
    public async Task AnEventOnTheResource_RefusesTheBooking_AndABookingRefusesAnEventAddedLater()
    {
        // Arrange: the field is taken 10:00-11:00 by an event added in the calendar; the 11:00 slot is booked.
        await using var harness = await CreateAsync();
        var field = await harness.CreateCalendarAsync(CalendarTestHarness.Room, "Field 1");
        var rental = Part(field.ItemId);
        var maintenance = await harness.CreateEventAsync(field.ItemId, new DateTime(2026, 11, 10, 10, 0, 0), new DateTime(2026, 11, 10, 11, 0, 0));

        Assert.True(maintenance.Succeeded);

        // Act
        var atTen = await HoldAsync(harness, NewBooking("rental", field.ItemId, TenOClock, "cart1"), rental);
        var atEleven = await HoldAsync(harness, NewBooking("rental", field.ItemId, ElevenOClock, "cart1"), rental);
        var mowing = await harness.CreateEventAsync(field.ItemId, new DateTime(2026, 11, 10, 11, 30, 0), new DateTime(2026, 11, 10, 12, 0, 0));

        // Assert
        Assert.False(atTen);
        Assert.True(atEleven);
        Assert.False(mowing.Succeeded);
        Assert.Contains(mowing.Errors, error => error.Code == CalendarError.ConflictCode);
    }

    [Fact]
    public async Task ASeries_ShowsOnlyTheTimeTheResourceIsTakenAt_AsFull_AndThatTimeIsRefused()
    {
        // Arrange: the field is taken on the second Tuesday of a weekly series at 10:00, by an event added in the calendar.
        await using var harness = await CreateAsync();
        var field = await harness.CreateCalendarAsync(CalendarTestHarness.Room, "Field 1");
        var rental = Part(field.ItemId);
        var maintenance = await harness.CreateEventAsync(field.ItemId, new DateTime(2026, 11, 10, 10, 0, 0), new DateTime(2026, 11, 10, 11, 0, 0));

        Assert.True(maintenance.Succeeded);
        Assert.Null(BookingSchedule.GetSeries("2026-11-03T10:00", "FREQ=WEEKLY;COUNT=3", 26, out var times));

        // Act
        var remaining = await harness.RunAsync(
            services => services.GetRequiredService<BookingCapacityService>().GetRemainingByKeyAsync("rental", rental, times, "cart1", TestContext.Current.CancellationToken),
            commit: false);
        var held = new List<bool>();

        foreach (var time in times)
        {
            held.Add(await HoldAsync(harness, NewBooking("rental", field.ItemId, time, "cart1"), rental));
        }

        // Assert
        Assert.Equal(1, remaining["2026-11-03T10:00"]);
        Assert.Equal(0, remaining[TenOClock]);
        Assert.Equal(1, remaining["2026-11-17T10:00"]);
        Assert.Equal(new[] { true, false, true }, held);
    }

    [Fact]
    public async Task CancelingTheBooking_FreesTheResource()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var field = await harness.CreateCalendarAsync(CalendarTestHarness.Room, "Field 1");
        var rental = Part(field.ItemId);
        var practice = Part(field.ItemId, capacity: 3);
        var booking = NewBooking("rental", field.ItemId, TenOClock, "cart1");

        Assert.True(await HoldAsync(harness, booking, rental));

        // Act: paid, then canceled.
        await UpdateAsync(harness, booking.ItemId, saved => saved.Status = BookingStatus.Confirmed);
        var confirmed = await FindEventAsync(harness, booking.ItemId);

        await harness.RunAsync(async services =>
        {
            var saved = await services.GetRequiredService<IBookingStore>().FindByIdAsync(booking.ItemId);

            await services.GetRequiredService<BookingCapacityService>().ReleaseAsync(saved, sold: false);
        });
        await UpdateAsync(harness, booking.ItemId, saved => saved.Status = BookingStatus.Canceled);

        var canceled = await FindEventAsync(harness, booking.ItemId);
        var practiceHeld = await HoldAsync(harness, NewBooking("practice", field.ItemId, TenOClock, "cart2"), practice);

        // Assert
        Assert.Equal(CalendarEventStatus.Confirmed, confirmed.Status);
        Assert.Contains(confirmed.Attendees, attendee => attendee.ResourceCalendarId == field.ItemId);
        Assert.Equal(CalendarEventStatus.Cancelled, canceled.Status);
        Assert.True(practiceHeld);
    }

    [Fact]
    public async Task AHoldGivenUpBeforeItWasSaved_LetsGoOfTheResource()
    {
        // Arrange: an order's first line is held, then its second line can't be booked.
        await using var harness = await CreateAsync();
        var field = await harness.CreateCalendarAsync(CalendarTestHarness.Room, "Field 1");
        var rental = Part(field.ItemId);
        var first = NewBooking("rental", field.ItemId, TenOClock, "cart1");

        await harness.RunAsync(async services => Assert.True(await services.GetRequiredService<BookingCapacityService>().HoldAsync(first, rental)));

        // Act
        await harness.RunAsync(services => services.GetRequiredService<BookingCapacityService>().CancelHoldAsync(first));
        var again = await HoldAsync(harness, NewBooking("rental", field.ItemId, TenOClock, "cart2"), rental);

        // Assert
        Assert.Null(await FindEventAsync(harness, first.ItemId));
        Assert.True(again);
    }

    [Fact]
    public async Task TheReservation_RunsUnderTheResourceCalendarsLock()
    {
        // Arrange
        var locks = new RecordingLock();
        await using var harness = await CreateAsync(services => services.Replace(ServiceDescriptor.Singleton<IDistributedLock>(locks)));
        var field = await harness.CreateCalendarAsync(CalendarTestHarness.Room, "Field 1");

        // Act
        Assert.True(await HoldAsync(harness, NewBooking("rental", field.ItemId, TenOClock, "cart1"), Part(field.ItemId)));

        // Assert: the calendar's own lock, taken while the product's capacity lock was held.
        var reservation = Assert.Single(locks.Taken, taken => taken.Key == CalendarLockKeys.Calendar(field.ItemId));

        Assert.Contains("BOOKING_SLOTS_rental", reservation.HeldAlready);
    }

    [Fact]
    public async Task TwoBookingsAtOnce_ForTheLastTimeOnTheResource_TakeOne()
    {
        // Arrange: two products that share the field, so only the field's lock and overlap check stand between them.
        await using var harness = await CreateAsync(services => services.Replace(ServiceDescriptor.Singleton<IDistributedLock, TimeOffKit.KeyedLock>()));
        var field = await harness.CreateCalendarAsync(CalendarTestHarness.Room, "Field 1");
        var bookings = Enumerable.Range(0, 4)
            .Select(index => (Booking: NewBooking("product" + index, field.ItemId, TenOClock, "cart" + index), Part: Part(field.ItemId)))
            .ToList();

        // Act
        var results = await Task.WhenAll(bookings.Select(item => Task.Run(() => HoldAsync(harness, item.Booking, item.Part), TestContext.Current.CancellationToken)));

        // Assert
        Assert.Single(results, held => held);

        var reserved = await harness.GetOccurrencesAsync(new CalendarOccurrenceQuery
        {
            ResourceCalendarIds = [field.ItemId],
            FromUtc = _tenUtc,
            ToUtc = _tenUtc.AddHours(1),
        });

        Assert.Single(reserved, occurrence => occurrence.Event.Status != CalendarEventStatus.Cancelled);
    }

    [Fact]
    public async Task ABookingAndACalendarEventAtOnce_ForTheSameTime_TakeOne()
    {
        // Arrange
        await using var harness = await CreateAsync(services => services.Replace(ServiceDescriptor.Singleton<IDistributedLock, TimeOffKit.KeyedLock>()));
        var field = await harness.CreateCalendarAsync(CalendarTestHarness.Room, "Field 1");

        // Act
        var booking = Task.Run(() => HoldAsync(harness, NewBooking("rental", field.ItemId, TenOClock, "cart1"), Part(field.ItemId)), TestContext.Current.CancellationToken);
        var calendarEvent = Task.Run(async () =>
        {
            try
            {
                return (await harness.CreateEventAsync(field.ItemId, new DateTime(2026, 11, 10, 10, 0, 0), new DateTime(2026, 11, 10, 11, 0, 0))).Succeeded;
            }
            catch (ConcurrencyException)
            {
                return false;
            }
        }, TestContext.Current.CancellationToken);

        await Task.WhenAll(booking, calendarEvent);

        // Assert
        Assert.NotEqual(booking.Result, calendarEvent.Result);
    }

    private static BookingPart Part(string resourceCalendarId, int capacity = 1)
    {
        return new BookingPart
        {
            Kind = BookingKind.TimeSlot,
            Capacity = capacity,
            SlotMinutes = 60,
            ResourceCalendarId = resourceCalendarId,
        };
    }

    private static Booking NewBooking(string contentItemId, string resourceCalendarId, string slotKey, string cartId)
    {
        var startsUtc = BookingSchedule.GetStartUtc(slotKey, TimeZoneInfo.FindSystemTimeZoneById("America/New_York")).Value;

        return new Booking
        {
            ItemId = global::OrchardCore.IdGenerator.GenerateId(),
            OrderId = "order-" + cartId,
            OrderNumber = "1001",
            CartId = cartId,
            ContentItemId = contentItemId,
            Title = contentItemId,
            Kind = BookingKind.TimeSlot,
            SlotKeys = [slotKey],
            ResourceCalendarId = resourceCalendarId,
            StartsUtc = startsUtc,
            EndsUtc = startsUtc.AddHours(1),
            Units = 1,
            People = 1,
            Seats = 1,
            Status = BookingStatus.Held,
            HoldExpiresUtc = CalendarTestHarness.Now.AddHours(1),
            CustomerName = "Coach " + cartId,
            CreatedUtc = CalendarTestHarness.Now,
            ModifiedUtc = CalendarTestHarness.Now,
        };
    }

    // Holds the booking and saves it, as an order does; a commit that loses a race on the resource counts as refused.
    private static async Task<bool> HoldAsync(CalendarTestHarness harness, Booking booking, BookingPart part)
    {
        try
        {
            return await harness.RunAsync(async services =>
            {
                if (!await services.GetRequiredService<BookingCapacityService>().HoldAsync(booking, part, TestContext.Current.CancellationToken))
                {
                    return false;
                }

                await services.GetRequiredService<IBookingStore>().CreateAsync(booking, TestContext.Current.CancellationToken);

                return true;
            });
        }
        catch (ConcurrencyException)
        {
            return false;
        }
    }

    private static Task<int> RemainingAsync(CalendarTestHarness harness, string contentItemId, BookingPart part, string slotKey, string cartId)
    {
        return harness.RunAsync(
            services => services.GetRequiredService<BookingCapacityService>().GetRemainingAsync(contentItemId, part, [slotKey], cartId, TestContext.Current.CancellationToken),
            commit: false);
    }

    private static Task UpdateAsync(CalendarTestHarness harness, string bookingId, Action<Booking> change)
    {
        return harness.RunAsync(async services =>
        {
            var store = services.GetRequiredService<IBookingStore>();
            var booking = await store.FindByIdAsync(bookingId);

            change(booking);
            booking.ModifiedUtc = CalendarTestHarness.Now.AddMinutes(5);
            await store.UpdateAsync(booking);
        });
    }

    private static Task<CalendarEvent> FindEventAsync(CalendarTestHarness harness, string bookingId)
    {
        return harness.RunAsync(
            async services =>
            {
                var events = await services.GetRequiredService<ICalendarEventManager>().FindBySourceAsync(BookingCalendarHandler.Source, bookingId);

                return events.Count > 0 ? events[0] : null;
            },
            commit: false);
    }

    private static Task<CalendarTestHarness> CreateAsync(Action<IServiceCollection> configure = null)
    {
        return CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddScoped<IBookingStore, BookingStore>();
                services.AddScoped<IBookingSlotStore, BookingSlotStore>();
                services.AddScoped<BookingCapacityService>();
                services.AddScoped<BookingCalendarHandler>();
                services.AddScoped<IBookingHandler>(serviceProvider => serviceProvider.GetRequiredService<BookingCalendarHandler>());
                services.AddScoped<IBookingReservationHandler>(serviceProvider => serviceProvider.GetRequiredService<BookingCalendarHandler>());
                services.AddScoped<IBookingSlotFilter, BookingCalendarSlotFilter>();
                services.AddCalendarType(BookingCalendarHandler.CalendarType, type => type
                    .ManagedByCode()
                    .AddEventType(BookingCalendarHandler.EventType, new LocalizationSource("Booking")));
                configure?.Invoke(services);
            },
            createSchema: async schemaBuilder =>
            {
                await schemaBuilder.CreateMapIndexTableAsync<BookingSlotIndex>(table => table
                    .Column<string>("ItemId", column => column.WithLength(26))
                    .Column<string>("ContentItemId", column => column.WithLength(26))
                    .Column<string>("SlotKey", column => column.WithLength(16))
                    .Column<DateTime>("StartsUtc")
                    .Column<int>("Remaining")
                    .Column<bool>("Closed"),
                    collection: BookingsConstants.CollectionName);
                await schemaBuilder.CreateMapIndexTableAsync<BookingIndex>(table => table
                    .Column<string>("ItemId", column => column.WithLength(26))
                    .Column<string>("OrderId", column => column.WithLength(26))
                    .Column<string>("ContentItemId", column => column.WithLength(26))
                    .Column<string>("CartId", column => column.Nullable().WithLength(26))
                    .Column<string>("Title", column => column.Nullable().WithLength(255))
                    .Column<string>("CustomerName", column => column.Nullable().WithLength(255))
                    .Column<DateTime>("StartsUtc")
                    .Column<int>("Status")
                    .Column<DateTime>("HoldExpiresUtc", column => column.Nullable())
                    .Column<DateTime>("CreatedUtc")
                    .Column<string>("UserId", column => column.Nullable().WithLength(26))
                    .Column<string>("CustomerEmail", column => column.Nullable().WithLength(255)),
                    collection: BookingsConstants.CollectionName);
            },
            indexProviders: [new BookingIndexProvider(), new BookingSlotIndexProvider()],
            collections: [BookingsConstants.CollectionName]);
    }

    // Records each lock taken, with the locks held at that moment, and serializes callers per key.
    private sealed class RecordingLock : IDistributedLock
    {
        private readonly TimeOffKit.KeyedLock _inner = new();
        private readonly ConcurrentDictionary<string, int> _held = new(StringComparer.Ordinal);

        public List<(string Key, string[] HeldAlready)> Taken { get; } = [];

        public async Task<ILocker> AcquireLockAsync(string key, TimeSpan? expiration = null)
        {
            var locker = await _inner.AcquireLockAsync(key, expiration);

            return Track(key, locker);
        }

        public async Task<(ILocker locker, bool locked)> TryAcquireLockAsync(string key, TimeSpan timeout, TimeSpan? expiration = null)
        {
            var (locker, locked) = await _inner.TryAcquireLockAsync(key, timeout, expiration);

            return locked ? (Track(key, locker), true) : (null, false);
        }

        public Task<bool> IsLockAcquiredAsync(string key)
        {
            return _inner.IsLockAcquiredAsync(key);
        }

        private Locker Track(string key, ILocker inner)
        {
            lock (Taken)
            {
                Taken.Add((key, [.. _held.Keys]));
            }

            _held[key] = 1;

            return new Locker(inner, () => _held.TryRemove(key, out _));
        }

        private sealed class Locker : ILocker
        {
            private readonly ILocker _inner;
            private readonly Action _released;

            public Locker(ILocker inner, Action released)
            {
                _inner = inner;
                _released = released;
            }

            public void Dispose()
            {
                _released();
                _inner.Dispose();
            }

            public async ValueTask DisposeAsync()
            {
                _released();
                await _inner.DisposeAsync();
            }
        }
    }
}
