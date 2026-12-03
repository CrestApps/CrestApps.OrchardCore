using CrestApps.OrchardCore.Scheduling.Models;
using CrestApps.OrchardCore.Scheduling.Services;
using CrestApps.OrchardCore.Scheduling.ViewModels;
using CrestApps.OrchardCore.Tests.Doubles;

namespace CrestApps.OrchardCore.Tests.Scheduling;

/// <summary>
/// Pins the rules the scheduling resource editor moved into <see cref="SchedulingResourceEditorRules"/>: the hours a new
/// resource starts with, what the editor shows, what it refuses and on which field, and what it applies.
/// </summary>
public sealed class SchedulingResourceEditorRulesTests
{
    /// <summary>
    /// A new resource works Monday to Friday, 09:00 to 17:00.
    /// </summary>
    [Fact]
    public void NewResource_WorksWeekdaysNineToFive()
    {
        // Arrange

        // Act
        var resource = SchedulingResourceEditorRules.NewResource();

        // Assert
        Assert.Equal([DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday], resource.WorkingHours.Select(hours => hours.Day));
        Assert.All(resource.WorkingHours, hours => Assert.Equal(("09:00", "17:00"), (hours.Start, hours.End)));
        Assert.True(resource.Enabled);
    }

    /// <summary>
    /// The editor shows the resource's values; a resource without a time zone shows the site's, and the old single shift
    /// calendar is shown with the others, once.
    /// </summary>
    [Fact]
    public void Fill_ShowsTheResource_WithTheSiteTimeZoneAsDefault()
    {
        // Arrange
        var resource = new SchedulingResource
        {
            Name = "Dr. Lee",
            Kind = SchedulingResourceKind.Staff,
            UserId = "user-1",
            CalendarId = "calendar-1",
            AvailabilityMode = SchedulingAvailabilityMode.Shifts,
            ShiftCalendarId = "shifts-old",
            ShiftCalendarIds = ["shifts-1", "shifts-old", ""],
            WorkingHours = [new SchedulingWorkingHours { Day = DayOfWeek.Monday, Start = "09:00", End = "12:00" }],
            Enabled = false,
        };
        var model = new SchedulingResourceViewModel();

        // Act
        SchedulingResourceEditorRules.Fill(model, resource, "America/New_York");

        // Assert
        Assert.Equal("Dr. Lee", model.Name);
        Assert.Equal(nameof(SchedulingResourceKind.Staff), model.Kind);
        Assert.Equal("user-1", model.UserId);
        Assert.Equal("calendar-1", model.CalendarId);
        Assert.Equal("America/New_York", model.TimeZoneId);
        Assert.Equal(nameof(SchedulingAvailabilityMode.Shifts), model.AvailabilityMode);
        Assert.Equal(["shifts-1", "shifts-old"], model.ShiftCalendarIds);
        Assert.Contains("Monday", model.WorkingHours);
        Assert.False(model.Enabled);
    }

    /// <summary>
    /// A missing name, each unreadable line and an unknown time zone are refused, in that order and on their fields; the
    /// resource is still changed, as the editor did, and the caller does not save it.
    /// </summary>
    [Fact]
    public void Apply_RefusesBadInput_OnItsFields_InOrder()
    {
        // Arrange
        var resource = new SchedulingResource { Name = "Before", TimeZoneId = "Europe/Paris" };
        var posted = new SchedulingResourceViewModel
        {
            Name = " ",
            WorkingHours = "Someday whenever\nMonday 09:00-12:00",
            DateOverrides = "tomorrow closed",
            TimeZoneId = "Mars/Olympus",
        };

        // Act
        var errors = SchedulingResourceEditorRules.Apply(resource, posted, RecipeRoundTrip.Localizer<SchedulingResourceEditorRulesTests>());

        // Assert
        Assert.Equal(
        [
            nameof(SchedulingResourceViewModel.Name),
            nameof(SchedulingResourceViewModel.WorkingHours),
            nameof(SchedulingResourceViewModel.WorkingHours),
            nameof(SchedulingResourceViewModel.TimeZoneId),
        ], errors.Select(error => error.Key));
        Assert.Equal("The name is required.", errors[0].Value.Value);
        Assert.Equal("This line can't be read: Someday whenever", errors[1].Value.Value);
        Assert.Equal("This line can't be read: tomorrow closed", errors[2].Value.Value);
        Assert.Equal("'Mars/Olympus' is not a time zone.", errors[3].Value.Value);
        Assert.Equal(string.Empty, resource.Name);
        Assert.Equal("Europe/Paris", resource.TimeZoneId);
        Assert.Equal(DayOfWeek.Monday, Assert.Single(resource.WorkingHours).Day);
    }

    /// <summary>
    /// Valid input is applied trimmed; a user is kept only for staff, unknown kinds and modes fall back to staff and
    /// working hours, and the shift calendars are kept once each without the old single one.
    /// </summary>
    [Fact]
    public void Apply_ValidInput_IsApplied()
    {
        // Arrange
        var room = new SchedulingResource { ShiftCalendarId = "shifts-old" };
        var staff = new SchedulingResource();
        var roomPosted = new SchedulingResourceViewModel
        {
            Name = "  Room 2 ",
            Kind = nameof(SchedulingResourceKind.Room),
            UserId = "user-1",
            CalendarId = " ",
            TimeZoneId = "Europe/Paris",
            AvailabilityMode = nameof(SchedulingAvailabilityMode.Shifts),
            ShiftCalendarIds = ["shifts-1", "shifts-1", " "],
            WorkingHours = "Tuesday 08:00-12:00",
            DateOverrides = "2026-12-24 closed",
            Enabled = false,
        };
        var staffPosted = new SchedulingResourceViewModel
        {
            Name = "Dr. Lee",
            Kind = "Robot",
            UserId = " user-2 ",
            CalendarId = "calendar-1",
            AvailabilityMode = "Whenever",
            Enabled = true,
        };

        // Act
        var roomErrors = SchedulingResourceEditorRules.Apply(room, roomPosted, RecipeRoundTrip.Localizer<SchedulingResourceEditorRulesTests>());
        var staffErrors = SchedulingResourceEditorRules.Apply(staff, staffPosted, RecipeRoundTrip.Localizer<SchedulingResourceEditorRulesTests>());

        // Assert
        Assert.Empty(roomErrors);
        Assert.Empty(staffErrors);
        Assert.Equal("Room 2", room.Name);
        Assert.Equal(SchedulingResourceKind.Room, room.Kind);
        Assert.Null(room.UserId);
        Assert.Null(room.CalendarId);
        Assert.Equal("Europe/Paris", room.TimeZoneId);
        Assert.Equal(SchedulingAvailabilityMode.Shifts, room.AvailabilityMode);
        Assert.Equal(["shifts-1"], room.ShiftCalendarIds);
        Assert.Null(room.ShiftCalendarId);
        Assert.Equal(DayOfWeek.Tuesday, Assert.Single(room.WorkingHours).Day);
        Assert.True(Assert.Single(room.DateOverrides).Closed);
        Assert.False(room.Enabled);
        Assert.Equal(SchedulingResourceKind.Staff, staff.Kind);
        Assert.Equal("user-2", staff.UserId);
        Assert.Equal("calendar-1", staff.CalendarId);
        Assert.Equal("UTC", staff.TimeZoneId);
        Assert.Equal(SchedulingAvailabilityMode.WorkingHours, staff.AvailabilityMode);
        Assert.Empty(staff.WorkingHours);
        Assert.True(staff.Enabled);
    }
}
