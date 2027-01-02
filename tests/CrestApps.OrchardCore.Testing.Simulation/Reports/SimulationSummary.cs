namespace CrestApps.OrchardCore.Testing.Simulation.Reports;

/// <summary>
/// What a series of runs came to, as it is written for the summary and the trend of a night.
/// </summary>
public sealed record SimulationSummary
{
    /// <summary>
    /// Gets what ran, such as <c>calls</c>.
    /// </summary>
    public required string Kind { get; init; }

    /// <summary>
    /// Gets the seed everything came from.
    /// </summary>
    public required string Seed { get; init; }

    /// <summary>
    /// Gets the commit that ran, when it is known.
    /// </summary>
    public string Commit { get; init; } = Environment.GetEnvironmentVariable("GITHUB_SHA");

    /// <summary>
    /// Gets how many scenarios ran.
    /// </summary>
    public int Runs { get; init; }

    /// <summary>
    /// Gets how many of them there were, such as calls or contacts.
    /// </summary>
    public long Count { get; init; }

    /// <summary>
    /// Gets how many events they took.
    /// </summary>
    public long Events { get; init; }

    /// <summary>
    /// Gets how long it took, in seconds.
    /// </summary>
    public double Seconds { get; init; }

    /// <summary>
    /// Gets how many of them each second took.
    /// </summary>
    public double PerSecond => Seconds > 0 ? Math.Round(Count / Seconds, 2) : 0;

    /// <summary>
    /// Gets what failed.
    /// </summary>
    public IReadOnlyList<SimulationFailure> Failures { get; init; } = [];

    /// <summary>
    /// Gets how many more failures there are that are written elsewhere, because not everybody may read them.
    /// </summary>
    public int PrivateFailures { get; init; }

    /// <summary>
    /// Gets a value indicating whether this is the file with the failures that not everybody may read.
    /// </summary>
    public bool IsPrivate { get; init; }
}
