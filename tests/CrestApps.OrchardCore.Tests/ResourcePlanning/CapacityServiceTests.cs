using CrestApps.Core.Services;
using CrestApps.OrchardCore.BusinessHours.Models;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.Workforce.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.ResourcePlanning;

/// <summary>
/// The capacity service (WP10-T02): each person's working time from their profile, their Staff contract or the site's
/// default day, or their published Workforce shifts; less Business Hours holidays, approved Workforce time off and the
/// absences of their calendars; in their own time zone.
/// </summary>
public sealed class CapacityServiceTests
{
    private static readonly DateOnly _monday = new(2026, 12, 7);

    [Fact]
    public async Task StaffContract_LessHolidayTimeOffAndCalendarAbsence()
    {
        // Arrange: 40 contracted hours on Staff, a holiday on Friday, a day off on Monday, two hours out of office on Tuesday.
        await using var kit = await ResourcePlanningKit.CreateAsync();
        kit.AddPerson("ana", member => member.ContractedHoursPerWeek = 40);
        kit.Holidays.DateExceptions.Add(new HoursDateException { Date = _monday.AddDays(4), Name = "Company day", Closed = true });
        kit.TimeOff.Add(new TimeOffRequest { WorkerId = "ana", StartDate = _monday, EndDate = _monday, Status = TimeOffRequestStatus.Approved });
        var calendar = await kit.Harness.CreateCalendarAsync(ResourcePlanningKit.AwayCalendar, "Ana", calendar => (calendar.OwnerKind, calendar.OwnerId) = (CalendarOwnerKind.User, "u-ana"));
        var away = await kit.Harness.CreateEventAsync(calendar.ItemId, new DateTime(2026, 12, 8, 13, 0, 0), new DateTime(2026, 12, 8, 15, 0, 0), calendarEvent =>
        {
            calendarEvent.EventType = "OutOfOffice";
            calendarEvent.TimeZoneId = ResourcePlanningKit.Zone;
        });
        Assert.True(away.Succeeded, string.Join("; ", away.Errors.Select(error => error.Message)));

        // Act
        var person = Assert.Single(await kit.RunAsync(services => services.GetRequiredService<ICapacityService>().GetCapacityAsync(["ana"], _monday, _monday.AddDays(6), cancellationToken: TestContext.Current.CancellationToken)));

        // Assert
        Assert.Null(person.Result.Error);
        Assert.Equal([0, 360, 480, 480, 0, 0, 0], person.Result.Cells.Select(cell => cell.CapacityMinutes));
        Assert.Equal(80, person.UtilizationTargetPercent);
    }

    [Fact]
    public async Task Automatic_PublishedShiftsReplaceTheContract()
    {
        // Arrange: a person with a 40-hour contract who has two published shifts this week.
        await using var kit = await ResourcePlanningKit.CreateAsync();
        kit.Holidays.DateExceptions.Clear();
        kit.AddPerson("bob", member => member.ContractedHoursPerWeek = 40);
        kit.AddShift("bob", new DateTime(2026, 12, 9, 8, 0, 0), new DateTime(2026, 12, 9, 16, 30, 0), breakMinutes: 30);
        kit.AddShift("bob", new DateTime(2026, 12, 12, 22, 0, 0), new DateTime(2026, 12, 13, 6, 0, 0));

        // Act
        var person = Assert.Single(await kit.RunAsync(services => services.GetRequiredService<ICapacityService>().GetCapacityAsync(["bob"], _monday, _monday.AddDays(6), cancellationToken: TestContext.Current.CancellationToken)));

        // Assert: Wednesday's shift less its break, and the Saturday night shift on Saturday.
        Assert.Equal([0, 0, 480, 0, 0, 480, 0], person.Result.Cells.Select(cell => cell.CapacityMinutes));
    }

    [Fact]
    public async Task Profile_ShiftPatternAndOwnTarget_InTheirOwnTimeZone()
    {
        // Arrange: a person in Berlin whose profile works Monday to Thursday, 07:00 to 17:00 with an hour's break.
        await using var kit = await ResourcePlanningKit.CreateAsync();
        kit.AddPerson("cy", member => member.TimeZoneId = "Europe/Berlin");
        await kit.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<ICatalogManager<CapacityProfile>>();
            var profile = await manager.NewAsync();

            profile.StaffMemberId = "cy";
            profile.Source = CapacitySourceKind.ShiftPattern;
            profile.Shifts = [new CapacityShiftPattern { Days = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday], Start = new TimeOnly(7, 0), End = new TimeOnly(17, 0), BreakMinutes = 60 }];
            profile.UtilizationTargetPercent = 70;

            var validation = await manager.ValidateAsync(profile);

            Assert.True(validation.Succeeded);
            await manager.CreateAsync(profile);
        });

        // Act
        var person = Assert.Single(await kit.RunAsync(services => services.GetRequiredService<ICapacityService>().GetCapacityAsync(["cy"], _monday, _monday.AddDays(6), cancellationToken: TestContext.Current.CancellationToken)));

        // Assert: the Friday holiday of the site's schedule is not on a working day of hers.
        Assert.Equal("Europe/Berlin", person.TimeZoneId);
        Assert.Equal(2160, person.Result.CapacityMinutes);
        Assert.Equal(70, person.UtilizationTargetPercent);
    }

    [Fact]
    public async Task Profile_OnePerPerson()
    {
        // Arrange
        await using var kit = await ResourcePlanningKit.CreateAsync();
        kit.AddPerson("ana");

        // Act
        var second = await kit.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<ICatalogManager<CapacityProfile>>();
            var first = await manager.NewAsync();

            first.StaffMemberId = "ana";
            first.Source = CapacitySourceKind.Contract;
            first.MinutesPerDay = 420;
            first.WorkDays = [DayOfWeek.Monday];
            await manager.CreateAsync(first);

            var other = await manager.NewAsync();

            other.StaffMemberId = "ana";
            other.Source = CapacitySourceKind.Automatic;

            return await manager.ValidateAsync(other);
        });

        // Assert
        Assert.False(second.Succeeded);
    }
}
