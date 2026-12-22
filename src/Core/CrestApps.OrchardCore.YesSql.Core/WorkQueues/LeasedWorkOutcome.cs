namespace CrestApps.OrchardCore.YesSql.Core.WorkQueues;

/// <summary>
/// How an attempt at an item of a leased work queue ended.
/// </summary>
/// <param name="Kind">How it ended.</param>
/// <param name="Reason">Why the work waits or was given up, or <see langword="null"/> when it is done.</param>
public readonly record struct LeasedWorkOutcome(LeasedWorkOutcomeKind Kind, string Reason)
{
    /// <summary>
    /// Gets the outcome of work that is done.
    /// </summary>
    public static LeasedWorkOutcome Done => new(LeasedWorkOutcomeKind.Done, null);

    /// <summary>
    /// Returns the outcome of work that couldn't start yet. It is tried again later without using up an attempt.
    /// </summary>
    /// <param name="reason">What it waits for.</param>
    /// <returns>The outcome.</returns>
    public static LeasedWorkOutcome Wait(string reason) => new(LeasedWorkOutcomeKind.Wait, reason);

    /// <summary>
    /// Returns the outcome of work that can never succeed.
    /// </summary>
    /// <param name="reason">Why it can't.</param>
    /// <returns>The outcome.</returns>
    public static LeasedWorkOutcome GiveUp(string reason) => new(LeasedWorkOutcomeKind.GiveUp, reason);
}
