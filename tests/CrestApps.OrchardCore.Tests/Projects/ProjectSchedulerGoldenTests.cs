using System.Diagnostics;
using CrestApps.OrchardCore.BusinessHours.Models;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Core.Scheduling;
using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Tests.Projects;

/// <summary>
/// The scheduler against the golden networks of <c>tests/fixtures/psa/projects/networks/</c> (WP09-T00, written with an
/// independent critical-path tool and never edited here): every expected field of every case, the refusals, and the
/// 2,000-task network within the recalculation budget of plan D-26.
/// </summary>
public sealed class ProjectSchedulerGoldenTests
{
    public static TheoryData<string, string> Cases()
    {
        var data = new TheoryData<string, string>();

        foreach (var (file, id) in SchedulerFixtureCases.All())
        {
            data.Add(file, id);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Network_MatchesGolden(string file, string id)
    {
        // Arrange
        var item = SchedulerFixtureCases.Load(file, id);
        var network = SchedulerFixtureCases.Network(item);

        // Act
        var result = new ProjectScheduler().Schedule(network);

        // Assert
        var differences = SchedulerFixtureCases.Compare(item, result);

        Assert.True(differences.Count == 0, $"{file} {id}:\n" + string.Join("\n", differences));
    }

    [Fact]
    public void Fixtures_AllTwentyNetworksAreRead()
    {
        // Act
        var files = SchedulerFixtureCases.All().Select(item => item.File).Distinct().Count();
        var cases = SchedulerFixtureCases.All().Count();

        // Assert
        Assert.Equal(20, files);
        Assert.Equal(44, cases);
    }

    [Fact]
    public void Cycle_Refused()
    {
        // Arrange
        var network = new ScheduleNetwork
        {
            ProjectStart = new DateOnly(2026, 12, 7),
            Calendar = HoursSchedule.OfficeWeek("America/New_York"),
            Tasks =
            [
                new ScheduleTask { Id = "a", Minutes = 480, DependsOn = [new ScheduleLink("c")] },
                new ScheduleTask { Id = "b", Minutes = 480, DependsOn = [new ScheduleLink("a", ProjectDependencyType.StartToStart)] },
                new ScheduleTask { Id = "c", Minutes = 480, DependsOn = [new ScheduleLink("b", ProjectDependencyType.FinishToFinish)] },
            ],
        };

        // Act
        var result = new ProjectScheduler().Schedule(network);

        // Assert
        Assert.Equal(ProjectsConstants.ScheduleErrors.Cycle, result.Error);
        Assert.Empty(result.Tasks);
    }

    [Fact]
    public void Pin_KeepsAndWarns()
    {
        // Arrange: b depends on a (two days) but is pinned to Monday afternoon.
        var network = new ScheduleNetwork
        {
            ProjectStart = new DateOnly(2026, 12, 7),
            Calendar = HoursSchedule.OfficeWeek("America/New_York"),
            Tasks =
            [
                new ScheduleTask { Id = "a", Minutes = 960 },
                new ScheduleTask { Id = "b", Minutes = 240, PinnedStartLocal = new DateTime(2026, 12, 7, 13, 0, 0), DependsOn = [new ScheduleLink("a")] },
            ],
        };

        // Act
        var result = new ProjectScheduler().Schedule(network);

        // Assert
        var pinned = result.Tasks.Single(task => task.Id == "b");

        Assert.Equal(new DateTime(2026, 12, 7, 13, 0, 0), pinned.StartLocal);
        Assert.True(pinned.PinConflict);
        Assert.True(result.Tasks.Single(task => task.Id == "a").TotalSlackMinutes < 0);
    }

    [Fact]
    public void NightShift_CountsTheHoursAfterMidnight()
    {
        // Arrange: open 22:00 to 06:00 from Monday to Friday, so a night is one eight-hour task.
        var network = new ScheduleNetwork
        {
            ProjectStart = new DateOnly(2026, 12, 7),
            Calendar = new HoursSchedule
            {
                TimeZoneId = "America/New_York",
                Windows = [.. Enumerable.Range((int)DayOfWeek.Monday, 5).Select(day => new HoursWindow { Day = (DayOfWeek)day, OpenMinute = 22 * 60, CloseMinute = 6 * 60 })],
            },
            Tasks =
            [
                new ScheduleTask { Id = "a", Minutes = 480 },
                new ScheduleTask { Id = "b", Minutes = 480, DependsOn = [new ScheduleLink("a")] },
            ],
        };

        // Act
        var result = new ProjectScheduler().Schedule(network);

        // Assert
        var first = result.Tasks.Single(task => task.Id == "a");
        var second = result.Tasks.Single(task => task.Id == "b");

        Assert.Equal(new DateTime(2026, 12, 7, 22, 0, 0), first.StartLocal);
        Assert.Equal(new DateTime(2026, 12, 8, 6, 0, 0), first.FinishLocal);
        Assert.Equal(new DateTime(2026, 12, 8, 22, 0, 0), second.StartLocal);
        Assert.Equal(new DateTime(2026, 12, 9, 6, 0, 0), second.FinishLocal);
    }

    [Fact]
    public void LargeNetwork_ScheduledWithinTheRecalculationBudget()
    {
        // Arrange
        var item = SchedulerFixtureCases.Load("20-large-2000-tasks.json", "large-2000-tasks");
        var network = SchedulerFixtureCases.Network(item);
        var scheduler = new ProjectScheduler();

        scheduler.Schedule(network);

        // Act
        var stopwatch = Stopwatch.StartNew();
        var result = scheduler.Schedule(network);
        stopwatch.Stop();

        // Assert: plan D-26 allows 2 s for the whole recalculation; the pure schedule is a small part of it.
        Assert.True(result.Succeeded);
        Assert.Equal(2000, result.Tasks.Count);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(2), $"Scheduling 2,000 tasks took {stopwatch.Elapsed}.");
    }
}
