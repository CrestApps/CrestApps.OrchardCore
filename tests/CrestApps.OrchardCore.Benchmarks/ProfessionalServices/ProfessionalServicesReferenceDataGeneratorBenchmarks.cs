using CrestApps.OrchardCore.Benchmarks.ProfessionalServices.ReferenceData;
using BenchmarkDotNet.Attributes;

namespace CrestApps.OrchardCore.Benchmarks.ProfessionalServices;

/// <summary>
/// Measures how fast the professional services reference data set streams, so the work packages that seed a store from it
/// (plan section 23, decision D-26) know the generation cost they add to a benchmark's setup.
/// </summary>
/// <remarks>
/// Run with:  dotnet run -c Release --project tests/CrestApps.OrchardCore.Benchmarks -- --filter *ProfessionalServicesReferenceData*
/// </remarks>
[MemoryDiagnoser]
[SimpleJob(warmupCount: 1, iterationCount: 5)]
public class ProfessionalServicesReferenceDataGeneratorBenchmarks
{
    private ProfessionalServicesReferenceDataGenerator _generator;

    /// <summary>
    /// Gets or sets the scale of the reference data set: 1% is the smoke size.
    /// </summary>
    [Params(0.01)]
    public double Scale { get; set; }

    [GlobalSetup]
    public void Setup()
        => _generator = ProfessionalServicesReferenceDataGenerator.Create(Scale);

    [Benchmark(Description = "Stream tickets")]
    public int StreamTickets()
        => _generator.Tickets().Count();

    [Benchmark(Description = "Stream time entries")]
    public int StreamTimeEntries()
        => _generator.TimeEntries().Count();

    [Benchmark(Description = "Stream project tasks")]
    public int StreamTasks()
        => _generator.Tasks().Count();
}
