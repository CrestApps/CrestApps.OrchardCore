namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// The ready-made scenario: what is done, what goes wrong and who goes first, all from one seed. A project with a world of
/// its own can use another type with the same runner, shrinker and failure file.
/// </summary>
/// <typeparam name="TOperation">The operations, as records that can be written as JSON.</typeparam>
/// <param name="Seed">The seed.</param>
/// <param name="Operations">What is done, in order.</param>
/// <param name="Faults">What goes wrong.</param>
/// <param name="Schedule">Who goes first. Empty means that the seed decides.</param>
public sealed record Scenario<TOperation>(
    string Seed,
    IReadOnlyList<TOperation> Operations,
    FaultPlan Faults,
    IReadOnlyList<ScheduleStep> Schedule);
