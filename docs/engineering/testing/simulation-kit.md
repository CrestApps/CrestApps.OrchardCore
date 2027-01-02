# Simulation kit

A simulation runs real code against a pretend world: thousands of calls, payments or shifts, with faults, in an order nobody would think of, and always the same for the same seed. The kit is the part every simulation needs. It is `tests/CrestApps.OrchardCore.Testing.Simulation`, and it references nothing of this repository and nothing of Orchard Core.

`tests/CrestApps.OrchardCore.Testing.Simulation.Services` shows the kit's clock and lock as the services modules take: `SimulationClock : IClock` and `SimulatedDistributedLock : IDistributedLock`.

## What to take

| You need | Take |
| --- | --- |
| The same numbers every time | `SimulationRandom`. Draw each concern from its own stream (`random.Stream("faults")`), so that one more draw for prices doesn't change the faults |
| Hours or weeks in a second | `SimulationQueue`. What happens is an event; taking the next one moves `queue.Clock`, a `TimeProvider`. `Task.Delay` and timers given that provider are events too |
| Real services in virtual time | `SimulationClock` for `IClock`, `queue.Clock` for `TimeProvider`, `SimulatedDistributedLock` for locks that expire by the virtual clock |
| Two people or two servers at once | `SimulationScheduler`. Each actor runs alone until `SimulationActor.YieldAsync("what is about to be done")`, and the seed decides who goes on |
| Something that goes wrong | `FaultInjector`. Ask it at each fault point; it draws by `FaultRate` or follows a `FaultPlan`. `Happened` is the plan that repeats what was drawn. Register the kinds of your boundary in `FaultKinds` |
| A failure that can be repeated | `ScenarioRunner`, `ScenarioCheck` and `FailureFile`. The check runs scenarios, makes the first failing one small, writes its file and says how to repeat it |
| One report for each cause of a night that ran in many parts | `SimulationSummary` and `SimulationFailure` as each part's result file, then `tests/CrestApps.OrchardCore.Testing.Simulation.Triage`, which groups them. `call_simulation.yml` shows the workflow |

## Rules

- **A scenario is data.** It is a record that can be written as JSON: `Scenario<TOperation>`, or a type of your own with an `IScenarioSimplifier<TScenario>`.
- **Everything random comes from the seed.** No `Random.Shared`, `Guid.NewGuid()` or `DateTime.UtcNow` in what decides the run. An id that is random anyway may not reach the trace.
- **A trace holds no real person.** Failure files are stored and sometimes published. Use numbers from the ranges kept for fiction (555-0100 to 555-0199).
- **A rule has an id.** A smaller scenario must break the same rule; another rule is another defect.
- **Actors wait for each other only at yield points.** An actor that waits for a database row another one holds never comes to its next point. After `BlockedAfter` in real time it counts as blocked and another actor goes on. The steps record it, and a replay does the same.
- **Change `SimulationKit.Version`** when a stored seed or schedule would give another run. Files of another version are refused.

## Repeating a failure

The message of a failed check ends with the line to run:

```bash
CRESTAPPS_SIMULATION_REPLAY=/tmp/simulation-failures/once-3f2a91c07b11.json dotnet test tests/<project>
```

The check then runs only the scenario of that file. Keep the file of a fixed defect as a fixture.

## Samples

- `tests/CrestApps.OrchardCore.Tests/Testing/Simulation/CallWeekSampleTests.cs`: callers and agents as pure events over twenty simulated weeks, compared with Erlang's formula. Start here for a model without services, such as a staffing day.
- `tests/CrestApps.OrchardCore.Tests/Testing/Simulation/ServiceOnSqliteSampleTests.cs`: a service with a real SQLite store, `IClock` and `IDistributedLock`, used by two people at once. Start here for real services without a site.
- `tests/CrestApps.OrchardCore.Tests/Testing/Simulation/ToySystems.cs`: ten small systems with one defect each, all found and made small.

The [call simulator](call-simulator.md) is the first simulation of a whole site.
