namespace CrestApps.OrchardCore.Throttling;

/// <summary>
/// The answer of the attempt limiter.
/// </summary>
/// <param name="Allowed">Whether the attempt may go ahead.</param>
/// <param name="Remaining">How many attempts are left in the window.</param>
/// <param name="RetryAfter">How long to wait before trying again, when refused.</param>
public readonly record struct AttemptLimitResult(bool Allowed, int Remaining, TimeSpan RetryAfter)
{
    /// <summary>
    /// An attempt that may go ahead with no limit applied.
    /// </summary>
    public static AttemptLimitResult Unlimited { get; } = new(true, int.MaxValue, TimeSpan.Zero);

    /// <summary>
    /// Gets a value indicating whether this failure is the one that used up the window and blocked the key. Exactly one
    /// caller sees it for each block, so it is the moment to tell the staff; a refusal because the counter couldn't be
    /// reached never sets it.
    /// </summary>
    public bool ReachedLimit { get; init; }

    /// <summary>
    /// Gets a value indicating whether the attempt was refused only because the counter couldn't be reached, such as its
    /// lock being contended: nothing was counted, and the key is not known to be blocked.
    /// </summary>
    public bool Unavailable { get; init; }
}
