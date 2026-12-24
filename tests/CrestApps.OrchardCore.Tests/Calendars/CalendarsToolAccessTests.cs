using System.Security.Claims;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Calendars.AI;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Security.Permissions;
using Calendar = CrestApps.OrchardCore.Calendars.Models.Calendar;

namespace CrestApps.OrchardCore.Tests.Calendars;

/// <summary>
/// Who may call the calendar tools whose answer depends on the event, the owner or the category the call names.
/// </summary>
public sealed class CalendarsToolAccessTests
{
    private const string OtherUserId = "user-2";

    [Fact]
    public async Task AnEvent_IsReadOnlyByThoseWhoMaySeeItsDetails()
    {
        // Arrange
        using var services = CreateServices((permission, resource) => permission == CalendarPermissions.AccessCalendars ||
            (permission == CalendarPermissions.ViewCalendarEvents && resource is CalendarEvent { ItemId: "shared-event" }));

        // Act
        var visible = await AIToolAccessTestServices.DecideAsync(GetCalendarEventTool.ToolName, services, new() { ["eventId"] = " shared-event " });
        var hidden = await AIToolAccessTestServices.DecideAsync(GetCalendarEventTool.ToolName, services, new() { ["eventId"] = "private-event" });
        var missing = await AIToolAccessTestServices.DecideAsync(GetCalendarEventTool.ToolName, services, new() { ["eventId"] = "missing" });
        var unnamed = await AIToolAccessTestServices.DecideAsync(GetCalendarEventTool.ToolName, services);

        // Assert
        Assert.True(visible.IsAllowed);
        Assert.False(hidden.IsAllowed);
        Assert.False(missing.IsAllowed);
        Assert.False(unnamed.IsAllowed);
        Assert.Equal(hidden.Reason, missing.Reason);
    }

    [Theory]
    [InlineData(GetCalendarEventTool.ToolName)]
    [InlineData(SaveCalendarTool.ToolName)]
    [InlineData(SaveCalendarCategoryTool.ToolName)]
    [InlineData(DeleteCalendarCategoryTool.ToolName)]
    public async Task EveryTool_NeedsThePermissionToUseCalendars(string toolName)
    {
        // Arrange
        using var services = CreateServices((permission, _) => permission != CalendarPermissions.AccessCalendars);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["eventId"] = "shared-event" });

        // Assert
        Assert.False(decision.IsAllowed);
    }

    [Theory]
    [InlineData("Personal", null, true)]
    [InlineData("Personal", AgentToolTestContext.UserId, true)]
    [InlineData("Personal", OtherUserId, false)]
    [InlineData("Team", "Editor", true)]
    public async Task ANewPersonalCalendar_IsTheCallersOwn(string type, string ownerId, bool expected)
    {
        // Arrange
        using var user = CreateServices((permission, _) => permission == CalendarPermissions.AccessCalendars);
        using var administrator = CreateServices((_, _) => true);
        var arguments = new Dictionary<string, object> { ["type"] = type, ["name"] = "Calendar", ["ownerId"] = ownerId };

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(SaveCalendarTool.ToolName, user, arguments);
        var administratorDecision = await AIToolAccessTestServices.DecideAsync(SaveCalendarTool.ToolName, administrator, arguments);

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
        Assert.True(administratorDecision.IsAllowed);
    }

    [Theory]
    [InlineData("my-calendar", null, true)]
    [InlineData("my-calendar", AgentToolTestContext.UserId, true)]
    [InlineData("my-calendar", OtherUserId, false)]
    [InlineData("team-calendar", "Editor", true)]
    [InlineData("missing", OtherUserId, true)]
    public async Task APersonalCalendar_KeepsItsOwner(string calendarId, string ownerId, bool expected)
    {
        // Arrange
        using var services = CreateServices((permission, _) => permission == CalendarPermissions.AccessCalendars);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(SaveCalendarTool.ToolName, services, new()
        {
            ["calendarId"] = calendarId,
            ["ownerId"] = ownerId,
        });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Theory]
    [InlineData(null, null, true)]
    [InlineData(null, true, false)]
    [InlineData("own-category", null, true)]
    [InlineData("own-category", true, false)]
    [InlineData("shared-category", null, false)]
    [InlineData("shared-category", false, false)]
    public async Task ASharedCategory_IsChangedOnlyByThoseWhoManageAllCalendars(string categoryId, bool? shared, bool expected)
    {
        // Arrange
        using var user = CreateServices((permission, _) => permission == CalendarPermissions.AccessCalendars);
        using var administrator = CreateServices((_, _) => true);
        var arguments = new Dictionary<string, object> { ["categoryId"] = categoryId, ["name"] = "Trips", ["shared"] = shared };

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(SaveCalendarCategoryTool.ToolName, user, arguments);
        var administratorDecision = await AIToolAccessTestServices.DecideAsync(SaveCalendarCategoryTool.ToolName, administrator, arguments);

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
        Assert.True(administratorDecision.IsAllowed);
    }

    [Theory]
    [InlineData("own-category", true)]
    [InlineData("shared-category", false)]
    public async Task ASharedCategory_IsDeletedOnlyByThoseWhoManageAllCalendars(string categoryId, bool expected)
    {
        // Arrange
        using var services = CreateServices((permission, _) => permission == CalendarPermissions.AccessCalendars);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(DeleteCalendarCategoryTool.ToolName, services, new() { ["categoryId"] = categoryId });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    private static ServiceProvider CreateServices(Func<Permission, object, bool> authorize)
    {
        var calendars = new Mock<ICalendarService>();
        calendars.Setup(service => service.FindByIdAsync("my-calendar", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Calendar { ItemId = "my-calendar", OwnerKind = CalendarOwnerKind.User, OwnerId = AgentToolTestContext.UserId });
        calendars.Setup(service => service.FindByIdAsync("team-calendar", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Calendar { ItemId = "team-calendar", OwnerKind = CalendarOwnerKind.Role, OwnerId = "Sales" });

        var access = new Mock<ICalendarAccessService>();
        access.Setup(service => service.GetAccessLevelAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<Calendar>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(CalendarAccessLevel.Manage);

        var types = new Mock<ICalendarTypeManager>();
        types.Setup(manager => manager.FindType("Personal")).Returns(new CalendarTypeDescriptor("Personal") { OwnerKind = CalendarOwnerKind.User });
        types.Setup(manager => manager.FindType("Team")).Returns(new CalendarTypeDescriptor("Team") { OwnerKind = CalendarOwnerKind.Role });

        var events = new Mock<ICalendarEventManager>();
        events.Setup(manager => manager.FindByIdAsync("shared-event", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CalendarEvent { ItemId = "shared-event", CalendarId = "team-calendar" });
        events.Setup(manager => manager.FindByIdAsync("private-event", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CalendarEvent { ItemId = "private-event", CalendarId = "team-calendar" });

        var categories = new Mock<ICalendarCategoryService>();
        categories.Setup(service => service.FindByIdAsync("own-category", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CalendarCategory { ItemId = "own-category", OwnerId = AgentToolTestContext.UserId });
        categories.Setup(service => service.FindByIdAsync("shared-category", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CalendarCategory { ItemId = "shared-category" });

        var services = AgentToolTestContext.CreateServices(authorize: authorize);

        services.AddSingleton(calendars.Object);
        services.AddSingleton(access.Object);
        services.AddSingleton(types.Object);
        services.AddSingleton(events.Object);
        services.AddSingleton(categories.Object);

        return services.BuildServiceProvider();
    }
}
