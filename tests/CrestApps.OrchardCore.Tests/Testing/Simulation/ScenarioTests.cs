using System.Diagnostics;
using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.Tests.Testing.Simulation;

/// <summary>
/// A failing scenario is found, made small, written down and repeated.
/// </summary>
public sealed class ScenarioTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"simulation-{Guid.NewGuid():N}");

    public static TheoryData<string> Toys => [.. ToySystems.All.Keys];

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Theory]
    [MemberData(nameof(Toys))]
    public async Task ADefect_IsFound_MadeSmall_AndRepeated(string toy)
    {
        // Arrange
        var check = CreateCheck(toy);

        // Act
        var failure = await Assert.ThrowsAsync<ScenarioFailedException>(() => check.RunAsync(Enumerable.Range(0, 1_000).Select(seed => ToySystems.Create((ulong)seed)), TestContext.Current.CancellationToken));
        var path = Assert.Single(Directory.GetFiles(_folder));
        var file = await FailureFile<Scenario<ToyOperation>>.ReadAsync(path, CreateRunner(toy), TestContext.Current.CancellationToken);
        var again = await Assert.ThrowsAsync<ScenarioFailedException>(() => check.ReplayAsync(path, TestContext.Current.CancellationToken));

        // Assert
        Assert.InRange(file.Scenario.Operations.Count, 1, 6);
        Assert.True(file.Original.Operations.Count >= file.Scenario.Operations.Count);
        Assert.Equal(file.RuleId, failure.RuleId);
        Assert.Equal(file.RuleId, again.RuleId);
        Assert.Contains(file.Seed, failure.Message, StringComparison.Ordinal);
        Assert.Contains(path, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFile_IsRepeatedInANewProcess_WhenTheVariableNamesIt()
    {
        // Arrange
        await Assert.ThrowsAsync<ScenarioFailedException>(() => CreateCheck("double send").RunAsync(Enumerable.Range(0, 1_000).Select(seed => ToySystems.Create((ulong)seed)), TestContext.Current.CancellationToken));
        var start = new ProcessStartInfo(Environment.ProcessPath)
        {
            RedirectStandardOutput = true,
            ArgumentList = { "-noColor", "-method", $"{typeof(ScenarioTests).FullName}.{nameof(Repeats_TheFileTheVariableNames)}" },
            Environment = { [ScenarioCheck<Scenario<ToyOperation>>.ReplayVariable] = Assert.Single(Directory.GetFiles(_folder)) },
        };

        if (!Path.GetFileNameWithoutExtension(Environment.ProcessPath).StartsWith("CrestApps", StringComparison.Ordinal))
        {
            // Started through a host: it takes the assembly first.
            start.ArgumentList.Insert(0, typeof(ScenarioTests).Assembly.Location);
        }

        // Act
        using var process = Process.Start(start);
        var output = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.True(process.ExitCode == 0, output);
        Assert.Contains("Total: 1", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Repeats_TheFileTheVariableNames()
    {
        // Arrange: without the variable, one scenario that is fine runs.
        var isReplay = Environment.GetEnvironmentVariable(ScenarioCheck<Scenario<ToyOperation>>.ReplayVariable) is not null;
        var fine = ToySystems.Create(1) with { Operations = [] };

        // Act
        var failure = await Record.ExceptionAsync(() => CreateCheck("double send").RunAsync([fine], TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(isReplay, failure is ScenarioFailedException);
    }

    [Fact]
    public async Task AFileOfAnotherKit_OrAnotherScenario_IsRefused()
    {
        // Arrange
        var runner = CreateRunner("rounding");
        var old = Path.Combine(_folder, "old.json");
        var other = Path.Combine(_folder, "other.json");
        await new FailureFile<Scenario<ToyOperation>> { KitVersion = 0, ScenarioType = runner.Name, ScenarioVersion = 1, Scenario = ToySystems.Create(1) }.WriteAsync(old, TestContext.Current.CancellationToken);
        await new FailureFile<Scenario<ToyOperation>> { ScenarioType = "calls", ScenarioVersion = 1, Scenario = ToySystems.Create(1) }.WriteAsync(other, TestContext.Current.CancellationToken);

        // Act
        var oldRefused = await Assert.ThrowsAsync<InvalidDataException>(() => FailureFile<Scenario<ToyOperation>>.ReadAsync(old, runner, TestContext.Current.CancellationToken));
        var otherRefused = await Assert.ThrowsAsync<InvalidDataException>(() => FailureFile<Scenario<ToyOperation>>.ReadAsync(other, runner, TestContext.Current.CancellationToken));

        // Assert
        Assert.Contains("version 0 of the simulation kit", oldRefused.Message, StringComparison.Ordinal);
        Assert.Contains("type 'calls'", otherRefused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AWorldOfItsOwn_GetsSmallerToo()
    {
        // Arrange: rooms with guests, and a room that holds four.
        var runner = new ScenarioRunner<int[]>("rooms", 1, (rooms, _) => Task.FromResult(new ScenarioResult(
            new SimulationTrace(),
            rooms.Any(guests => guests > 4) ? [new BrokenRule("full", "too many guests")] : [])));
        int[] first = [1, 4, 90, 2, 7, 3];

        // Act
        var shrunk = await new ScenarioShrinker<int[]>(runner, new RoomSimplifier()).ShrinkAsync(first, await runner.RunAsync(first, TestContext.Current.CancellationToken), "full", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([5], shrunk.Scenario);
        Assert.InRange(shrunk.Runs, 1, 200);
    }

    [Fact]
    public async Task AnExceptionIsABrokenRule_AndAnUnknownFaultIsRefused()
    {
        // Arrange
        var runner = new ScenarioRunner<int>("throws", 1, (_, _) => throw new InvalidOperationException("No."));
        var kinds = new FaultKinds().Add("duplicate", "A notice comes twice.");

        // Act
        var result = await runner.RunAsync(1, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("exception:InvalidOperationException", Assert.Single(result.BrokenRules).RuleId);
        kinds.Validate(new FaultPlan([new(new("carrier", "notice", 1), new Fault("duplicate"))]));
        Assert.Throws<InvalidOperationException>(() => kinds.Validate(new FaultPlan([new(new("carrier", "notice", 1), new Fault("fire"))])));
    }

    private ScenarioCheck<Scenario<ToyOperation>> CreateCheck(string toy)
        => new(CreateRunner(toy), new ScenarioSimplifier<ToyOperation>(operation => operation.Value > 0 ? [operation with { Value = operation.Value / 2 }] : []))
        {
            FailureFolder = _folder,
            Fix = (scenario, result) => result.Faults is null ? scenario : scenario with { Faults = result.Faults },
            GetSeed = scenario => scenario.Seed,
        };

    private static ScenarioRunner<Scenario<ToyOperation>> CreateRunner(string toy)
        => new($"toy: {toy}", 1, (scenario, _) => Task.FromResult(ToySystems.All[toy](scenario)));

    private sealed class RoomSimplifier : IScenarioSimplifier<int[]>
    {
        public IEnumerable<int[]> Simplify(int[] scenario)
        {
            foreach (var rooms in ListSimplifier.Remove(scenario))
            {
                yield return [.. rooms];
            }

            for (var index = 0; index < scenario.Length; index++)
            {
                foreach (var guests in new[] { scenario[index] / 2, scenario[index] - 1 })
                {
                    if (guests >= 0 && guests < scenario[index])
                    {
                        int[] smaller = [.. scenario];
                        smaller[index] = guests;

                        yield return smaller;
                    }
                }
            }
        }
    }
}
