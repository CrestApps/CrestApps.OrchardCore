namespace CrestApps.OrchardCore.Throttling;

/// <summary>
/// A named limit on attempts.
/// </summary>
public sealed class AttemptLimitPolicy
{
    /// <summary>
    /// Gets or sets the name the policy is registered and overridden by.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets how many attempts or failures a key may have in a window. Zero or less disables the policy.
    /// </summary>
    public int PermitLimit { get; set; }

    /// <summary>
    /// Gets or sets the window the limit applies to.
    /// </summary>
    public TimeSpan Window { get; set; }

    /// <summary>
    /// Gets or sets how long a key that reached the limit stays blocked. Zero refuses until the window ends.
    /// </summary>
    public TimeSpan BlockDuration { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a success clears the counter.
    /// </summary>
    public bool ResetOnSuccess { get; set; }
}
