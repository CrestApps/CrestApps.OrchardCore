namespace CrestApps.OrchardCore.Testing.Simulation.Reports;

/// <summary>
/// Failures with the same cause, as they are reported.
/// </summary>
/// <param name="Key">A short name of the cause that is the same every night, to find what was reported before.</param>
/// <param name="Title">The title.</param>
/// <param name="Body">What to write, in Markdown.</param>
/// <param name="IsPrivate">Whether it must not be written where everybody can read it.</param>
public sealed record SimulationFailureGroup(string Key, string Title, string Body, bool IsPrivate);
