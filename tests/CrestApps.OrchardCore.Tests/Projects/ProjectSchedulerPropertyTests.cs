using CrestApps.OrchardCore.BusinessHours.Models;
using CrestApps.OrchardCore.Projects.Core.Scheduling;
using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Tests.Projects;

/// <summary>
/// Properties of the scheduler on random networks (plan M11 M): every link holds, no task starts before the project,
/// a finish is its start plus its working minutes, slack is never negative without pins, and a critical chain ends at
/// the project finish.
/// </summary>
public sealed class ProjectSchedulerPropertyTests
{
    public static TheoryData<int> Seeds()
        => [.. Enumerable.Range(1, 25)];

    [Theory]
    [MemberData(nameof(Seeds))]
    public void RandomNetwork_EveryLinkHolds_CriticalPathHasZeroSlack(int seed)
    {
        // Arrange
        var random = new Random(seed);
        var network = RandomNetwork(random, count: 60);

        // Act
        var result = new ProjectScheduler().Schedule(network);

        // Assert
        Assert.True(result.Succeeded, result.Error);

        var byId = result.Tasks.ToDictionary(task => task.Id, StringComparer.Ordinal);
        var minutes = network.Tasks.ToDictionary(task => task.Id, task => task.Minutes, StringComparer.Ordinal);
        var projectFinish = result.Tasks.Max(task => task.EarlyFinish);

        foreach (var task in network.Tasks)
        {
            var scheduled = byId[task.Id];

            Assert.True(scheduled.EarlyStart >= 0);
            Assert.Equal(scheduled.EarlyStart + task.Minutes, scheduled.EarlyFinish);
            Assert.True(scheduled.TotalSlackMinutes >= 0, $"{task.Id} has negative slack without pins.");
            Assert.Equal(scheduled.TotalSlackMinutes <= 0, scheduled.Critical);

            foreach (var link in task.DependsOn)
            {
                var predecessor = byId[link.TaskId];
                var bound = link.Type switch
                {
                    ProjectDependencyType.FinishToStart => predecessor.EarlyFinish + link.LagMinutes,
                    ProjectDependencyType.StartToStart => predecessor.EarlyStart + link.LagMinutes,
                    ProjectDependencyType.FinishToFinish => predecessor.EarlyFinish + link.LagMinutes - task.Minutes,
                    _ => predecessor.EarlyStart + link.LagMinutes - task.Minutes,
                };

                Assert.True(scheduled.EarlyStart >= bound, $"{task.Id} starts at {scheduled.EarlyStart}, before its link to {link.TaskId} allows ({bound}).");
            }
        }

        Assert.Contains(result.Tasks, task => task.Critical && task.EarlyFinish == projectFinish);
        Assert.Contains(result.Tasks, task => task.Critical && task.EarlyStart == 0);
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void RandomNetwork_ScheduledTwice_SameDates(int seed)
    {
        // Arrange
        var network = RandomNetwork(new Random(seed), count: 40);
        var scheduler = new ProjectScheduler();

        // Act
        var first = scheduler.Schedule(network);
        var second = scheduler.Schedule(network);

        // Assert
        Assert.Equal(first.Tasks.Select(task => (task.StartLocal, task.FinishLocal, task.TotalSlackMinutes)), second.Tasks.Select(task => (task.StartLocal, task.FinishLocal, task.TotalSlackMinutes)));
    }

    // A random acyclic network: each task depends only on tasks before it, with every link type and lags and leads.
    private static ScheduleNetwork RandomNetwork(Random random, int count)
    {
        var tasks = new List<ScheduleTask>();
        var types = Enum.GetValues<ProjectDependencyType>();

        for (var i = 0; i < count; i++)
        {
            var links = new List<ScheduleLink>();
            var predecessors = i == 0 ? 0 : random.Next(0, Math.Min(3, i) + 1);

            foreach (var predecessor in Enumerable.Range(0, i).OrderBy(_ => random.Next()).Take(predecessors))
            {
                links.Add(new ScheduleLink($"t{predecessor}", types[random.Next(types.Length)], random.Next(-240, 961)));
            }

            tasks.Add(new ScheduleTask
            {
                Id = $"t{i}",
                Minutes = random.Next(0, 10) == 0 ? 0 : random.Next(1, 41) * 60,
                DependsOn = links,
            });
        }

        var calendar = HoursSchedule.OfficeWeek("America/New_York");

        calendar.DateExceptions.Add(new HoursDateException { Date = new DateOnly(2026, 12, 25), Closed = true });
        calendar.DateExceptions.Add(new HoursDateException { Date = new DateOnly(2027, 1, 1), Closed = true });

        return new ScheduleNetwork { ProjectStart = new DateOnly(2026, 12, 7), Calendar = calendar, Tasks = tasks };
    }
}
