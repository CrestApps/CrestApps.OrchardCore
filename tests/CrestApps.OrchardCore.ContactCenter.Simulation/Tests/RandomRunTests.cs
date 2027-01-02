using System.Globalization;
using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.ContactCenter.Simulation.Tests;

/// <summary>
/// Random runs, each from its own seed.
/// </summary>
public sealed class RandomRunTests(SimulatedSiteFixture fixture) : IClassFixture<SimulatedSiteFixture>
{
    /// <summary>
    /// The environment variable with how many seeds run, or, with a comma, which ones.
    /// </summary>
    private const string SeedsVariable = "CRESTAPPS_SIMULATION_SEEDS";

    public static TheoryData<int> Seeds { get; } = ReadSeeds(Environment.GetEnvironmentVariable(SeedsVariable));

    [Theory]
    [MemberData(nameof(Seeds))]
    public async Task Run_WithFaults_KeepsEveryPromise(int seed)
    {
        // Arrange
        var scenario = CallScenarioGenerator.Create(SimulationSeed.Parse($"v1:{seed:x16}"), calls: 30, agents: 5);

        // Act
        var world = await CallWorld.RunAsync(fixture.Site, scenario, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        SimulationAssert.Holds(world);
    }

    private static TheoryData<int> ReadSeeds(string value)
    {
        if (value?.Contains(',', StringComparison.Ordinal) == true)
        {
            return [.. value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(text => int.Parse(text, CultureInfo.InvariantCulture))];
        }

        return [.. Enumerable.Range(1, int.TryParse(value, CultureInfo.InvariantCulture, out var count) ? count : 4)];
    }
}
