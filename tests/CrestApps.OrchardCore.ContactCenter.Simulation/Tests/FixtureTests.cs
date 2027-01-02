using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.ContactCenter.Simulation.Tests;

/// <summary>
/// What once went wrong, and was put right, stays right.
/// </summary>
public sealed partial class FixtureTests(SimulatedSiteFixture fixture) : IClassFixture<SimulatedSiteFixture>
{
    public static TheoryData<string> Files { get; } = [.. Directory.EnumerateFiles(GetFolder(), "*.json").Select(Path.GetFileName).Order(StringComparer.Ordinal)];

    [Theory]
    [MemberData(nameof(Files))]
    public async Task Replay_OfSomethingThatWentWrong_BreaksNothing(string name)
    {
        // Arrange
        var path = Path.Combine(GetFolder(), name);
        var file = await FailureFile<CallScenario>.ReadAsync(path, CallScenarioCheck.CreateRunner(fixture.Site), TestContext.Current.CancellationToken);
        await using var other = file.Scenario.Settings.Carrier == CarrierKind.Contracts
            ? null
            : await SimulatedSite.StartAsync(SimulatedSiteFixture.Start, file.Scenario.Settings.CreateFace());

        // Act
        var world = await CallWorld.RunAsync(other ?? fixture.Site, file.Scenario, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        SimulationAssert.Holds(world);
    }

    [Theory]
    [MemberData(nameof(Files))]
    public async Task File_HoldsOnlyNumbersMadeForFiction(string name)
    {
        // Act
        var text = await File.ReadAllTextAsync(Path.Combine(GetFolder(), name), TestContext.Current.CancellationToken);

        // Assert
        Assert.All(TelephoneNumbers().Matches(text), match => Assert.Matches(@"^\+1\d{3}55501\d{2}$", match.Value));
    }

    private static string GetFolder()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);

        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "CrestApps.OrchardCore.slnx")))
        {
            folder = folder.Parent;
        }

        return Path.Combine(folder?.FullName ?? throw new DirectoryNotFoundException("The repository wasn't found."), "tests", "fixtures", "call-simulation");
    }

    [GeneratedRegex(@"\+\d{8,15}")]
    private static partial Regex TelephoneNumbers();
}
