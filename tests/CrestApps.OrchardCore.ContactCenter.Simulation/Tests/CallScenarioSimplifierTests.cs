using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.ContactCenter.Simulation.Tests;

/// <summary>
/// A large scenario becomes a small one that breaks the same rule, and survives being written down.
/// </summary>
public sealed class CallScenarioSimplifierTests
{
    [Fact]
    public async Task Shrink_OfTwoHundredCalls_KeepsOnlyWhatBreaksTheRule()
    {
        // Arrange
        var culprit = new CallOperation { Kind = CallOperationKind.Agent, Agent = 7, Action = AgentAction.TransfersOutside, AfterMs = 70_000, Person = 1_001 };
        var scenario = CallScenarioGenerator.Create(SimulationSeed.Parse(TestScenarios.Seed), calls: 200, agents: 10);

        scenario = scenario with
        {
            Settings = scenario.Settings with { Mode = DialerMode.Power },
            Operations = [.. scenario.Operations, culprit],
            Faults = new FaultPlan([.. Enumerable.Range(1, 20).Select(hit => TestScenarios.Fault("webhook", "answered", CarrierFaults.Lost, hit))]),
        };

        // Breaks when an agent sends somebody on in a power campaign, while a person who was lost is on the line.
        var runner = new ScenarioRunner<CallScenario>(CallScenarioCheck.Name, CallScenarioCheck.Version, (candidate, _) =>
        {
            var breaks = candidate.Settings.Mode == DialerMode.Power &&
                candidate.Operations.Any(operation => operation.Action == AgentAction.TransfersOutside) &&
                candidate.Operations.Any(operation => operation.Kind == CallOperationKind.CallIn) &&
                candidate.Faults.Items.Count > 0;

            return Task.FromResult(new ScenarioResult(new SimulationTrace(), breaks ? [new BrokenRule("I14", "Silence.")] : []));
        });

        // Act
        var result = await runner.RunAsync(scenario, TestContext.Current.CancellationToken);
        var shrunk = await new ScenarioShrinker<CallScenario>(runner, new CallScenarioSimplifier()).ShrinkAsync(scenario, result, "I14", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(2, shrunk.Scenario.Operations.Count);
        Assert.Single(shrunk.Scenario.Agents);
        Assert.Single(shrunk.Scenario.Faults.Items);
        Assert.Equal(1, shrunk.Scenario.Faults.Items[0].Point.Hit);
        Assert.Equal(DialerMode.Power, shrunk.Scenario.Settings.Mode);
        Assert.InRange(shrunk.Runs, 1, ScenarioShrinker<CallScenario>.DefaultMaximumRuns);
    }

    [Fact]
    public async Task FailureFile_WrittenAndRead_HoldsTheSameScenario()
    {
        // Arrange
        var scenario = CallScenarioGenerator.Create(SimulationSeed.Parse(TestScenarios.Seed), calls: 20, agents: 3, new FaultPlan([TestScenarios.Fault("command", "dial", CarrierFaults.Late, 2, milliseconds: 500)]));
        var runner = new ScenarioRunner<CallScenario>(CallScenarioCheck.Name, CallScenarioCheck.Version, (_, _) => Task.FromResult(new ScenarioResult(new SimulationTrace(), [])));
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

        try
        {
            // Act
            await new FailureFile<CallScenario> { ScenarioType = runner.Name, ScenarioVersion = runner.Version, RuleId = "I1", Scenario = scenario }.WriteAsync(path, TestContext.Current.CancellationToken);
            var read = await FailureFile<CallScenario>.ReadAsync(path, runner, TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal(scenario.Seed, read.Scenario.Seed);
            Assert.Equal(scenario.Settings, read.Scenario.Settings);
            Assert.Equal(scenario.Agents, read.Scenario.Agents);
            Assert.Equal(scenario.Operations, read.Scenario.Operations);
            Assert.Equal(scenario.Faults.Items[0].Point, read.Scenario.Faults.Items[0].Point);
            Assert.Equal(scenario.Faults.Items[0].Fault.Arguments, read.Scenario.Faults.Items[0].Fault.Arguments);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
