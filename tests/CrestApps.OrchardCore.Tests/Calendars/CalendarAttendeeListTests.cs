using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
using CrestApps.OrchardCore.Users;
using Moq;

namespace CrestApps.OrchardCore.Tests.Calendars;

/// <summary>
/// Pins what the event editor's Attendees card moved into <see cref="CalendarAttendeeList"/>: users, outside guests and
/// resources become attendees, an attendee already invited keeps their answer, and a guest that is not an email address is
/// reported and left out.
/// </summary>
public sealed class CalendarAttendeeListTests
{
    private static readonly DateTime _responded = new(2026, 11, 2, 9, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Users come first with their account's name and email, then guests, then resources, which are booked as accepted.
    /// </summary>
    [Fact]
    public async Task BuildAsync_MakesUsersGuestsAndResourcesAttendees()
    {
        // Arrange
        var invalid = new List<string>();

        // Act
        var attendees = await CalendarAttendeeList.BuildAsync(
            [],
            ["ada"],
            ["Grace Hopper <grace@example.com>", "linus@example.com"],
            ["room-1"],
            Lookup(),
            Calendars().Object,
            invalid.Add);

        // Assert
        Assert.Empty(invalid);
        Assert.Collection(
            attendees,
            user =>
            {
                Assert.Equal("ada", user.UserId);
                Assert.Equal("ada", user.Name);
                Assert.Equal("ada@example.com", user.Email);
                Assert.Equal(CalendarAttendeeRole.Required, user.Role);
            },
            guest =>
            {
                Assert.Null(guest.UserId);
                Assert.Equal("grace@example.com", guest.Email);
                Assert.Equal("Grace Hopper", guest.Name);
                Assert.Equal(CalendarAttendeeRole.Required, guest.Role);
            },
            guest =>
            {
                Assert.Equal("linus@example.com", guest.Email);
                Assert.Null(guest.Name);
            },
            resource =>
            {
                Assert.Equal("room-1", resource.ResourceCalendarId);
                Assert.Equal("Room 1", resource.Name);
                Assert.Equal(CalendarAttendeeRole.Resource, resource.Role);
                Assert.Equal(CalendarAttendeeResponse.Accepted, resource.Response);
            });
    }

    /// <summary>
    /// An attendee who was already invited keeps their answer, when they answered and their answer link; the organizer
    /// stays the organizer.
    /// </summary>
    [Fact]
    public async Task BuildAsync_AlreadyInvited_KeepTheirAnswer()
    {
        // Arrange
        CalendarAttendee[] current =
        [
            new() { UserId = "ada", Role = CalendarAttendeeRole.Organizer, Response = CalendarAttendeeResponse.Accepted, RespondedUtc = _responded, ResponseToken = "ada-token" },
            new() { Email = "GRACE@example.com", Role = CalendarAttendeeRole.Optional, Response = CalendarAttendeeResponse.Declined, RespondedUtc = _responded, ResponseToken = "grace-token" },
            new() { UserId = "dropped", Response = CalendarAttendeeResponse.Tentative },
        ];

        // Act
        var attendees = await CalendarAttendeeList.BuildAsync(current, ["ada"], ["grace@example.com"], [], Lookup(), Calendars().Object, _ => { });

        // Assert
        Assert.Equal(2, attendees.Count);
        var ada = attendees[0];
        Assert.Equal(CalendarAttendeeRole.Organizer, ada.Role);
        Assert.Equal(CalendarAttendeeResponse.Accepted, ada.Response);
        Assert.Equal(_responded, ada.RespondedUtc);
        Assert.Equal("ada-token", ada.ResponseToken);
        var grace = attendees[1];
        Assert.Equal(CalendarAttendeeRole.Required, grace.Role);
        Assert.Equal(CalendarAttendeeResponse.Declined, grace.Response);
        Assert.Equal("grace-token", grace.ResponseToken);
    }

    /// <summary>
    /// Each guest that is not an email address is reported and left out; the others are still added.
    /// </summary>
    [Fact]
    public async Task BuildAsync_InvalidGuest_IsReportedAndLeftOut()
    {
        // Arrange
        var invalid = new List<string>();

        // Act
        var attendees = await CalendarAttendeeList.BuildAsync([], [], ["not an address", "linus@example.com", "also wrong"], [], Lookup(), Calendars().Object, invalid.Add);

        // Assert
        Assert.Equal(["not an address", "also wrong"], invalid);
        Assert.Equal(["linus@example.com"], attendees.Select(attendee => attendee.Email));
    }

    /// <summary>
    /// An unknown user is left out, and blank or repeated resources are booked once.
    /// </summary>
    [Fact]
    public async Task BuildAsync_UnknownUsersAndRepeatedResources_AreLeftOut()
    {
        // Arrange
        var calendars = Calendars();

        // Act
        var attendees = await CalendarAttendeeList.BuildAsync([], ["ada", "nobody"], [], ["room-1", " ", "room-1", null], Lookup(), calendars.Object, _ => { });

        // Assert
        Assert.Equal(["user:ada", "resource:room-1"], attendees.Select(attendee => attendee.GetKey()));
        calendars.Verify(service => service.FindByIdAsync("room-1", It.IsAny<CancellationToken>()), Times.Once);
    }

    private static CalendarUserLookup Lookup()
    {
        var search = new Mock<IUserSearchService>();
        search
            .Setup(service => service.GetAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IEnumerable<string> ids, CancellationToken _) => ids
                .Where(id => id == "ada")
                .Select(id => new UserSearchResult { UserId = id, UserName = id, Email = id + "@example.com", IsEnabled = true })
                .ToList());

        return new CalendarUserLookup(search.Object);
    }

    private static Mock<ICalendarService> Calendars()
    {
        var calendars = new Mock<ICalendarService>();
        calendars
            .Setup(service => service.FindByIdAsync("room-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Calendar { ItemId = "room-1", Name = "Room 1", OwnerKind = CalendarOwnerKind.Resource });

        return calendars;
    }
}
