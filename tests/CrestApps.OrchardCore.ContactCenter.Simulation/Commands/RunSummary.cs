namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// What a series of runs came to, as it is written for the trend and the summary of a nightly run.
/// </summary>
internal sealed record RunSummary
{
    /// <summary>
    /// Gets what ran: <c>calls</c> or <c>rules</c>.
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
    /// Gets how many calls the carrier saw, or how many contacts were compared.
    /// </summary>
    public long Count { get; init; }

    /// <summary>
    /// Gets how many events the calls took.
    /// </summary>
    public long Events { get; init; }

    /// <summary>
    /// Gets how long it took, in seconds.
    /// </summary>
    public double Seconds { get; init; }

    /// <summary>
    /// Gets how many calls or contacts each second took.
    /// </summary>
    public double PerSecond => Seconds > 0 ? Math.Round(Count / Seconds, 2) : 0;

    /// <summary>
    /// Gets what failed.
    /// </summary>
    public IReadOnlyList<RunFailure> Failures { get; init; } = [];
}
