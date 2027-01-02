using BenchmarkDotNet.Attributes;
using CrestApps.OrchardCore.Benchmarks.ProfessionalServices.ReferenceData;
using CrestApps.OrchardCore.BusinessHours.Models;
using CrestApps.OrchardCore.Projects.Core.Scheduling;
using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Benchmarks.ProfessionalServices;

/// <summary>
/// Measures the project scheduler on the first project of the professional services reference data set, which holds the 2,000 tasks of
/// the recalculation budget (plan section 23, decision D-26: recalculating a 2,000-task project in 2 s at p95). The
/// scheduler is the pure part of a recalculation; the rest is reading the tasks and saving the ones that changed.
/// </summary>
/// <remarks>
/// Run with:  dotnet run -c Release --project tests/CrestApps.OrchardCore.Benchmarks -- --filter *ProjectScheduler*
/// </remarks>
[MemoryDiagnoser]
[SimpleJob(warmupCount: 2, iterationCount: 10)]
public class ProjectSchedulerBenchmarks
{
    private readonly ProjectScheduler _scheduler = new();
    private ScheduleNetwork _network;

    [GlobalSetup]
    public void Setup()
    {
        var generator = ProfessionalServicesReferenceDataGenerator.Create(1);
        var project = generator.Projects().First();
        var tasks = generator.TasksOf(project).ToList();

        _network = new ScheduleNetwork
        {
            ProjectStart = project.StartDate,
            Calendar = HoursSchedule.OfficeWeek("America/New_York"),
            Tasks = [.. tasks.Select(task => new ScheduleTask
            {
                Id = task.Id,
                Minutes = task.DurationMinutes,
                DependsOn = [.. task.PredecessorTaskIds.Select(predecessor => new ScheduleLink(predecessor))],
            })],
        };
    }

    [Benchmark(Description = "Schedule the 2,000-task reference project")]
    public int Schedule()
        => _scheduler.Schedule(_network).Tasks.Count;
}
