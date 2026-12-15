using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Dispatch.Core.Services;
using CrestApps.OrchardCore.Dispatch.Services;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Tests.Workforce;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Dispatch;

/// <summary>
/// What the dispatch board loads for a day, which moved from <c>DispatchBoardController</c> into
/// <see cref="DispatchBoardDayQuery"/>. These pin what the board showed before the move: the day from midnight to
/// midnight in the dispatch time zone; the technicians by name, with their team and availability; the day's scheduled
/// visits; and the visits waiting for a time. A team filter keeps the team's technicians and their visits.
/// </summary>
public sealed class DispatchBoardDayQueryTests
{
    /// <summary>
    /// Without a filter, the board shows every technician by name, the day's scheduled visits and the unscheduled ones.
    /// </summary>
    [Fact]
    public async Task LoadAsync_ShowsTheTechniciansAndTheDaysVisits()
    {
        // Arrange
        await using var kit = await DispatchKit.CreateAsync();
        var ben = await kit.AddTechnicianAsync("Ben Field");
        var ana = await kit.AddTechnicianAsync("Ana Field");

        await kit.PublishShiftsAsync(ana, ben);

        var (_, heat) = await kit.AddJobAsync("No heat", DispatchKit.South);
        var (_, fan) = await kit.AddJobAsync("Noisy fan", DispatchKit.Depot);

        Assert.True((await kit.AssignAsync(fan, DispatchKit.Monday(10), ana)).Succeeded);

        // Act
        var everyTeam = await LoadAsync(kit, teamId: null);
        var team = await LoadAsync(kit, kit.Team.ItemId);

        // Assert
        Assert.Equal(CalendarTime.ToUtc(PlanningKit.Monday.ToDateTime(TimeOnly.MinValue), PlanningKit.Zone), everyTeam.FromUtc);
        Assert.Equal(CalendarTime.ToUtc(PlanningKit.Monday.AddDays(1).ToDateTime(TimeOnly.MinValue), PlanningKit.Zone), everyTeam.ToUtc);
        Assert.Equal(["Ana Field", "Ben Field"], everyTeam.Rows.Select(row => row.Worker.DisplayName));
        Assert.All(everyTeam.Rows, row => Assert.Equal(kit.Team.ItemId, row.Team?.ItemId));
        Assert.All(everyTeam.Rows, row => Assert.NotEmpty(row.Availability.Open));
        Assert.Equal([fan.ItemId], everyTeam.Scheduled.Select(visit => visit.ItemId));
        Assert.Equal([heat.ItemId], everyTeam.Unscheduled.Select(visit => visit.ItemId));
        Assert.Equal(["Ana Field", "Ben Field"], team.Rows.Select(row => row.Worker.DisplayName));
        Assert.Equal([fan.ItemId], team.Scheduled.Select(visit => visit.ItemId));
    }

    private static Task<DispatchBoardDay> LoadAsync(DispatchKit kit, string teamId)
        => kit.Harness.RunAsync(services => DispatchBoardDayQuery.LoadAsync(
            services.GetRequiredService<DispatchResources>(),
            services.GetRequiredService<IDispatchService>(),
            services.GetRequiredService<ITeamManager>(),
            PlanningKit.Monday,
            PlanningKit.Zone,
            teamId,
            capability: null), commit: false);
}
