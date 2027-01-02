using BenchmarkDotNet.Attributes;
using CrestApps.OrchardCore.Benchmarks.ProfessionalServices.ReferenceData;
using CrestApps.OrchardCore.ResourcePlanning.Core.Capacity;
using CrestApps.OrchardCore.ResourcePlanning.Models;

namespace CrestApps.OrchardCore.Benchmarks.ProfessionalServices;

/// <summary>
/// Measures the pure part of the resource planning board for 200 people over 12 weeks (plan section 23, decision D-26:
/// the resource board in 1.5 s at p95): each person's capacity and demand by day from their contract, a holiday and
/// three allocations, then summed into weekly columns. The rest of the board is reading the people, their allocations
/// and their inputs, which <c>ResourcePlanningBoardTests.Board_200PeopleTwelveWeeks_WithinBudget</c> measures on SQLite.
/// </summary>
/// <remarks>
/// Run with:  dotnet run -c Release --project tests/CrestApps.OrchardCore.Benchmarks -- --filter *ResourceBoard*
/// </remarks>
[MemoryDiagnoser]
[SimpleJob(warmupCount: 2, iterationCount: 10)]
public class ResourceBoardBenchmarks
{
    private static readonly DateOnly _start = new(2026, 11, 16);

    private readonly List<(CapacityInput Input, List<CapacityDemand> Demands)> _people = [];

    [GlobalSetup]
    public void Setup()
    {
        var generator = new ProfessionalServicesReferenceDataGenerator(ProfessionalServicesReferenceDataSize.Reference with { Staff = 200 });

        foreach (var staff in generator.Staff())
        {
            _people.Add((
                new CapacityInput
                {
                    TimeZoneId = staff.TimeZoneId,
                    ContractMinutesPerDay = staff.ContractMinutesPerDay,
                    WorkDays = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday],
                    Holidays = [new DateOnly(2026, 11, 26), new DateOnly(2026, 12, 25)],
                },
                [
                    new CapacityDemand { Id = "a", Kind = AllocationKind.Hard, Start = _start, End = _start.AddDays(27), MinutesPerDay = 240 },
                    new CapacityDemand { Id = "b", Kind = AllocationKind.Soft, Start = _start.AddDays(14), End = _start.AddDays(55), TotalMinutes = 6000 },
                    new CapacityDemand { Id = "c", Kind = AllocationKind.Hard, Start = _start.AddDays(56), End = _start.AddDays(83), MinutesPerDay = 300 },
                ]));
        }
    }

    [Benchmark(Description = "Capacity and demand of 200 people over 12 weeks, by week")]
    public int Board()
    {
        var overallocatedWeeks = 0;

        foreach (var (input, demands) in _people)
        {
            var result = CapacityCalculator.Calculate(input, _start, _start.AddDays(83), demands);

            for (var week = 0; week < 12; week++)
            {
                var from = _start.AddDays(week * 7);
                var to = from.AddDays(6);

                if (result.Cells.Any(cell => cell.Date >= from && cell.Date <= to && cell.IsOverallocated))
                {
                    overallocatedWeeks++;
                }
            }
        }

        return overallocatedWeeks;
    }
}
