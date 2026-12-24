using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using Calendar = CrestApps.OrchardCore.Calendars.Models.Calendar;

namespace CrestApps.OrchardCore.Tests.Calendars;

/// <summary>
/// Resource calendars with parts (a ground that splits into fields) and bookings that take part of a calendar's capacity.
/// </summary>
public sealed class CalendarHierarchyTests
{
    private const string Hall = "Hall";

    [Fact]
    public async Task BookingTheWhole_BlocksEveryPart()
    {
        // Arrange
        await using var harness = await CalendarTestHarness.CreateAsync();
        var (ground, field1, field2) = await CreateGroundAsync(harness);

        var whole = await harness.CreateEventAsync(ground.ItemId, Local(10), Local(12));

        // Act
        var onField1 = await harness.CreateEventAsync(field1.ItemId, Local(10, 30), Local(11));
        var onField2 = await harness.CreateEventAsync(field2.ItemId, Local(11, 30), Local(12, 30));
        var afterwards = await harness.CreateEventAsync(field1.ItemId, Local(12), Local(13));

        // Assert
        Assert.True(whole.Succeeded);
        Assert.False(onField1.Succeeded);
        Assert.Equal(CalendarError.ConflictCode, Assert.Single(onField1.Errors).Code);
        Assert.Contains("Ground", Assert.Single(onField1.Errors).Message, StringComparison.Ordinal);
        Assert.False(onField2.Succeeded);
        Assert.True(afterwards.Succeeded);
    }

    [Fact]
    public async Task BookingAPart_BlocksTheWhole_ButNotThePartsBesideIt()
    {
        // Arrange
        await using var harness = await CalendarTestHarness.CreateAsync();
        var (ground, field1, field2) = await CreateGroundAsync(harness);

        await harness.CreateEventAsync(field1.ItemId, Local(10), Local(12));

        // Act
        var beside = await harness.CreateEventAsync(field2.ItemId, Local(10), Local(12));
        var whole = await harness.CreateEventAsync(ground.ItemId, Local(11), Local(13));
        var wholeLater = await harness.CreateEventAsync(ground.ItemId, Local(12), Local(13));

        // Assert
        Assert.True(beside.Succeeded);
        Assert.False(whole.Succeeded);
        Assert.Equal(CalendarError.ConflictCode, Assert.Single(whole.Errors).Code);
        Assert.True(wholeLater.Succeeded);
    }

    [Fact]
    public async Task BookingThroughResourceAttendees_FollowsTheHierarchy()
    {
        // Arrange
        await using var harness = await CalendarTestHarness.CreateAsync();
        var (ground, field1, field2) = await CreateGroundAsync(harness);
        var club = await harness.CreateCalendarAsync(CalendarTestHarness.General, "Club");

        await harness.CreateEventAsync(club.ItemId, Local(9), Local(10), e => e.Attendees.Add(new CalendarAttendee { ResourceCalendarId = field1.ItemId }));

        // Act
        var wholeGround = await harness.CreateEventAsync(club.ItemId, Local(9, 30), Local(11), e => e.Attendees.Add(new CalendarAttendee { ResourceCalendarId = ground.ItemId }));
        var otherField = await harness.CreateEventAsync(club.ItemId, Local(9, 30), Local(11), e => e.Attendees.Add(new CalendarAttendee { ResourceCalendarId = field2.ItemId }));
        var declinedField = await harness.CreateEventAsync(club.ItemId, Local(9, 30), Local(11), e => e.Attendees.Add(new CalendarAttendee
        {
            ResourceCalendarId = field1.ItemId,
            Response = CalendarAttendeeResponse.Declined,
        }));

        // Assert
        Assert.False(wholeGround.Succeeded);
        Assert.True(otherField.Succeeded);
        Assert.True(declinedField.Succeeded);
    }

    [Fact]
    public async Task GrandParent_BlocksGrandChildren_AndTheOtherWayAround()
    {
        // Arrange
        await using var harness = await CalendarTestHarness.CreateAsync();
        var venue = await harness.CreateCalendarAsync(CalendarTestHarness.Room, "Venue");
        var ground = await harness.CreateCalendarAsync(CalendarTestHarness.Room, "Ground", c => c.ParentCalendarId = venue.ItemId);
        var field = await harness.CreateCalendarAsync(CalendarTestHarness.Room, "Field", c => c.ParentCalendarId = ground.ItemId);

        await harness.CreateEventAsync(field.ItemId, Local(9), Local(10));

        // Act
        var onVenue = await harness.CreateEventAsync(venue.ItemId, Local(9), Local(10));
        var venueLater = await harness.CreateEventAsync(venue.ItemId, Local(14), Local(15));
        var fieldDuringVenue = await harness.CreateEventAsync(field.ItemId, Local(14, 30), Local(15, 30));

        // Assert
        Assert.False(onVenue.Succeeded);
        Assert.True(venueLater.Succeeded);
        Assert.False(fieldDuringVenue.Succeeded);
    }

    [Fact]
    public async Task Event_TakesItsCapacityUnits_OfItsOwnCalendar()
    {
        // Arrange
        await using var harness = await CalendarTestHarness.CreateAsync();
        var office = await harness.CreateCalendarAsync(CalendarTestHarness.Office, "Third floor");

        // Act
        var both = await harness.CreateEventAsync(office.ItemId, Local(9), Local(17), e =>
        {
            e.EventType = "InOffice";
            e.CapacityUnits = 2;
        });
        var one = await harness.CreateEventAsync(office.ItemId, Local(12), Local(13), e => e.EventType = "InOffice");
        var tooMany = await harness.CreateEventAsync(office.ItemId, Local(18), Local(19), e =>
        {
            e.EventType = "InOffice";
            e.CapacityUnits = 3;
        });
        var none = await harness.CreateEventAsync(office.ItemId, Local(18), Local(19), e =>
        {
            e.EventType = "InOffice";
            e.CapacityUnits = 0;
        });

        // Assert
        Assert.True(both.Succeeded);
        Assert.False(one.Succeeded);
        Assert.False(tooMany.Succeeded);
        Assert.Equal(nameof(CalendarEvent.CapacityUnits), Assert.Single(tooMany.Errors).Field);
        Assert.False(none.Succeeded);
        Assert.Contains(none.Errors, error => error.Field == nameof(CalendarEvent.CapacityUnits));
    }

    [Fact]
    public async Task ResourceAttendee_TakesItsOwnCapacityUnits_AndPartsCountTowardTheWhole()
    {
        // Arrange
        await using var harness = await CalendarTestHarness.CreateAsync(services =>
            services.AddCalendarType(Hall, type => type.WithOwner(CalendarOwnerKind.Resource).LimitConcurrent(10)));
        var hall = await harness.CreateCalendarAsync(Hall, "Sports hall", c => c.Capacity = 10);
        var court = await harness.CreateCalendarAsync(Hall, "Court A", c =>
        {
            c.Capacity = 6;
            c.ParentCalendarId = hall.ItemId;
        });
        var club = await harness.CreateCalendarAsync(CalendarTestHarness.General, "Club");

        await harness.CreateEventAsync(club.ItemId, Local(9), Local(10), e => e.Attendees.Add(new CalendarAttendee { ResourceCalendarId = court.ItemId, CapacityUnits = 5 }));

        // Act
        var fitsInTheHall = await harness.CreateEventAsync(club.ItemId, Local(9), Local(10), e => e.Attendees.Add(new CalendarAttendee { ResourceCalendarId = hall.ItemId, CapacityUnits = 5 }));
        var overfillsTheHall = await harness.CreateEventAsync(club.ItemId, Local(9), Local(10), e => e.Attendees.Add(new CalendarAttendee { ResourceCalendarId = hall.ItemId }));
        var eventUnits = await harness.CreateEventAsync(club.ItemId, Local(11), Local(12), e =>
        {
            e.CapacityUnits = 7;
            e.Attendees.Add(new CalendarAttendee { ResourceCalendarId = court.ItemId });
        });

        // Assert
        Assert.True(fitsInTheHall.Succeeded);
        Assert.False(overfillsTheHall.Succeeded);
        Assert.False(eventUnits.Succeeded);
        Assert.Equal(nameof(CalendarEvent.CapacityUnits), Assert.Single(eventUnits.Errors).Field);
    }

    [Fact]
    public async Task Parent_MustBeAnotherResource_AndNeverMakeACircle()
    {
        // Arrange
        await using var harness = await CalendarTestHarness.CreateAsync();
        var (ground, field1, _) = await CreateGroundAsync(harness);
        var general = await harness.CreateCalendarAsync(CalendarTestHarness.General, "Company");

        // Act
        var underGeneral = await SaveParentAsync(harness, field1.ItemId, general.ItemId);
        var generalUnderGround = await SaveParentAsync(harness, general.ItemId, ground.ItemId);
        var circle = await SaveParentAsync(harness, ground.ItemId, field1.ItemId);
        var itself = await SaveParentAsync(harness, ground.ItemId, ground.ItemId);
        var missing = await SaveParentAsync(harness, field1.ItemId, "missing");

        // Assert
        Assert.All([underGeneral, generalUnderGround, circle, itself, missing], result =>
        {
            Assert.False(result.Succeeded);
            Assert.Contains(result.Errors, error => error.Field == nameof(Calendar.ParentCalendarId));
        });
    }

    [Fact]
    public async Task DeletingAParent_MovesItsPartsUp()
    {
        // Arrange
        await using var harness = await CalendarTestHarness.CreateAsync();
        var venue = await harness.CreateCalendarAsync(CalendarTestHarness.Room, "Venue");
        var ground = await harness.CreateCalendarAsync(CalendarTestHarness.Room, "Ground", c => c.ParentCalendarId = venue.ItemId);
        var field = await harness.CreateCalendarAsync(CalendarTestHarness.Room, "Field", c => c.ParentCalendarId = ground.ItemId);

        // Act
        await harness.RunAsync(async services =>
        {
            var calendars = services.GetRequiredService<ICalendarService>();

            await calendars.DeleteAsync(await calendars.FindByIdAsync(ground.ItemId));
        });

        var moved = await harness.RunAsync(services => services.GetRequiredService<ICalendarService>().FindByIdAsync(field.ItemId).AsTask(), commit: false);

        // Assert
        Assert.Equal(venue.ItemId, moved.ParentCalendarId);
    }

    [Fact]
    public async Task LinkedCalendarIds_AreTheFamily_InOrdinalOrder_AndBookingsLockThemAll()
    {
        // Arrange
        var locks = new RecordingDistributedLock();

        await using var harness = await CalendarTestHarness.CreateAsync(services => services.AddSingleton<IDistributedLock>(locks));
        var (ground, field1, field2) = await CreateGroundAsync(harness);
        var standalone = await harness.CreateCalendarAsync(CalendarTestHarness.Room, "Standalone");

        // Act
        var linked = await harness.RunAsync(services => services.GetRequiredService<ICalendarService>().GetLinkedCalendarIdsAsync([field1.ItemId, standalone.ItemId]), commit: false);
        var booked = await harness.CreateEventAsync(field1.ItemId, Local(9), Local(10));

        // Assert
        Assert.Equal(new[] { ground.ItemId, field1.ItemId, standalone.ItemId }.Order(StringComparer.Ordinal), linked);
        Assert.DoesNotContain(field2.ItemId, linked);
        Assert.True(booked.Succeeded);
        Assert.Equal(new[] { CalendarLockKeys.Calendar(ground.ItemId), CalendarLockKeys.Calendar(field1.ItemId) }.Order(StringComparer.Ordinal), locks.Keys);
    }

    [Fact]
    public async Task BusyTime_OfAPart_IncludesBookingsOfTheWholeAndTheWhole_IncludesItsParts()
    {
        // Arrange
        await using var harness = await CalendarTestHarness.CreateAsync();
        var (ground, field1, field2) = await CreateGroundAsync(harness);

        var wholeBooking = await harness.CreateEventAsync(ground.ItemId, Local(9), Local(10));
        var fieldBooking = await harness.CreateEventAsync(field2.ItemId, Local(14), Local(15));

        // Act
        var (field1Busy, groundBusy) = await harness.RunAsync(async services =>
        {
            var availability = services.GetRequiredService<ICalendarAvailabilityService>();

            return (
                await availability.GetBusyAsync(Query(field1.ItemId)),
                await availability.GetBusyAsync(Query(ground.ItemId)));
        }, commit: false);

        // Assert
        var forField = Assert.Single(field1Busy);
        Assert.Equal(field1.ItemId, forField.CalendarId);
        Assert.Equal(wholeBooking.Value.ItemId, forField.EventId);
        Assert.Equal(new[] { wholeBooking.Value.ItemId, fieldBooking.Value.ItemId }, groundBusy.Select(interval => interval.EventId));
        Assert.All(groundBusy, interval => Assert.Equal(ground.ItemId, interval.CalendarId));
    }

    private static CalendarBusyQuery Query(string calendarId)
    {
        return new CalendarBusyQuery
        {
            CalendarIds = [calendarId],
            FromUtc = new DateTime(2026, 11, 2, 0, 0, 0, DateTimeKind.Utc),
            ToUtc = new DateTime(2026, 11, 4, 0, 0, 0, DateTimeKind.Utc),
            IncludeBusyTimeSources = false,
        };
    }

    private static async Task<(Calendar Ground, Calendar Field1, Calendar Field2)> CreateGroundAsync(CalendarTestHarness harness)
    {
        var ground = await harness.CreateCalendarAsync(CalendarTestHarness.Room, "Ground");
        var field1 = await harness.CreateCalendarAsync(CalendarTestHarness.Room, "Field 1", c => c.ParentCalendarId = ground.ItemId);
        var field2 = await harness.CreateCalendarAsync(CalendarTestHarness.Room, "Field 2", c => c.ParentCalendarId = ground.ItemId);

        return (ground, field1, field2);
    }

    private static Task<CalendarResult<Calendar>> SaveParentAsync(CalendarTestHarness harness, string calendarId, string parentId)
    {
        return harness.RunAsync(async services =>
        {
            var calendars = services.GetRequiredService<ICalendarService>();
            var calendar = await calendars.FindByIdAsync(calendarId);

            calendar.ParentCalendarId = parentId;

            return await calendars.UpdateAsync(calendar);
        }, commit: false);
    }

    private static DateTime Local(int hour, int minute = 0, int day = 2)
    {
        return new DateTime(2026, 11, day, hour, minute, 0);
    }

    private sealed class RecordingDistributedLock : IDistributedLock
    {
        public List<string> Keys { get; } = [];

        public Task<ILocker> AcquireLockAsync(string key, TimeSpan? expiration = null)
        {
            Keys.Add(key);

            return Task.FromResult<ILocker>(new Locker());
        }

        public Task<(ILocker locker, bool locked)> TryAcquireLockAsync(string key, TimeSpan timeout, TimeSpan? expiration = null)
        {
            Keys.Add(key);

            return Task.FromResult<(ILocker, bool)>((new Locker(), true));
        }

        public Task<bool> IsLockAcquiredAsync(string key)
            => Task.FromResult(false);

        private sealed class Locker : ILocker
        {
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;

            public void Dispose()
            {
            }
        }
    }
}
