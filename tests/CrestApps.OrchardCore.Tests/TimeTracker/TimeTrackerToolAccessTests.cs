using System.Security.Claims;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.AI;
using CrestApps.OrchardCore.TimeTracker.AI.Access;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using CrestApps.OrchardCore.Workforce;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.TimeTracker;

/// <summary>
/// Who may see and clock their own time: whoever may track it in Time Tracker, or the worker whose time the Workforce time
/// clock keeps, with the permissions of the My Work page.
/// </summary>
public sealed class TimeTrackerToolAccessTests
{
    private const string WorkforceClock = "Workforce.TimeClock";

    [Theory]
    [InlineData(GetMyTimeStatusTool.ToolName)]
    [InlineData(ClockMyTimeTool.ToolName)]
    public async Task OwnTimeKeptByTimeTracker_NeedsThePermissionToTrackIt(string toolName)
    {
        // Arrange
        using var holder = CreateServices(null, TimeTrackerPermissions.TrackOwnTime);
        using var worker = CreateServices(null, WorkforcePermissions.UseWorkforcePortal, WorkforcePermissions.PunchTime);

        // Act
        var allowed = await AIToolAccessTestServices.DecideAsync(toolName, holder);
        var refused = await AIToolAccessTestServices.DecideAsync(toolName, worker);

        // Assert
        Assert.True(allowed.IsAllowed);
        Assert.False(refused.IsAllowed);
    }

    [Fact]
    public async Task OwnTimeKeptByTheWorkforceClock_IsReadByItsWorker()
    {
        // Arrange
        using var services = CreateServices(WorkforceClock);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(GetMyTimeStatusTool.ToolName, services);

        // Assert
        Assert.True(decision.IsAllowed);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public async Task APunchOnTheWorkforceClock_NeedsThePermissionsOfTheMyWorkPage(bool usesPortal, bool mayPunch, bool expected)
    {
        // Arrange
        var held = new List<Permission> { TimeTrackerPermissions.TrackOwnTime };

        if (usesPortal)
        {
            held.Add(WorkforcePermissions.UseWorkforcePortal);
        }

        if (mayPunch)
        {
            held.Add(WorkforcePermissions.PunchTime);
        }

        using var services = CreateServices(WorkforceClock, [.. held]);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(ClockMyTimeTool.ToolName, services, new() { ["punch"] = "In" });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Fact]
    public async Task TimeKeptByAClockThatTakesNoPunches_NeedsThePermissionToTrackIt()
    {
        // Arrange
        using var services = CreateServices("Workforce.TimeOff", WorkforcePermissions.UseWorkforcePortal, WorkforcePermissions.PunchTime);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(ClockMyTimeTool.ToolName, services);

        // Assert
        Assert.False(decision.IsAllowed);
    }

    [Theory]
    [InlineData("TrackOwnTime", true)]
    [InlineData("PunchTime", false)]
    [InlineData("UseWorkforcePortal,PunchTime", true)]
    public async Task TheTools_CanBePicked_WithThePermissionsOfEitherClock(string permissionNames, bool expected)
    {
        // Arrange
        var names = permissionNames.Split(',');
        using var services = AgentToolTestContext.CreateServices(authorize: (permission, _) => names.Contains(permission.Name)).BuildServiceProvider();
        var policy = ActivatorUtilities.CreateInstance<OwnTimePolicy>(services);

        // Act
        var canPick = await policy.CanOfferAsync(new ClaimsPrincipal(new ClaimsIdentity("test")));

        // Assert
        Assert.Equal(expected, canPick);
    }

    [Fact]
    public void TheWorkforcePermissions_HaveTheNamesWorkforceGivesThem()
    {
        // Act & Assert
        Assert.Equal(WorkforcePermissions.UseWorkforcePortal.Name, OwnTimePolicy.UseWorkforcePortal.Name);
        Assert.Equal(WorkforcePermissions.PunchTime.Name, OwnTimePolicy.PunchTime.Name);
    }

    private static ServiceProvider CreateServices(string keptBy, params Permission[] held)
    {
        var names = held.Select(permission => permission.Name).ToHashSet(StringComparer.Ordinal);
        var services = AgentToolTestContext.CreateServices(authorize: (permission, _) => names.Contains(permission.Name));

        var clock = new Mock<IExternalTimeClock>();
        clock.Setup(item => item.FindAsync(AgentToolTestContext.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(keptBy is null ? null : new ExternalTimeClockInfo { Id = keptBy, Name = "Clock" });

        var punches = new Mock<IExternalTimeClockPunches>();
        punches.SetupGet(item => item.ClockId).Returns(WorkforceClock);

        services.AddSingleton(clock.Object);
        services.AddSingleton(punches.Object);

        return services.BuildServiceProvider();
    }
}
