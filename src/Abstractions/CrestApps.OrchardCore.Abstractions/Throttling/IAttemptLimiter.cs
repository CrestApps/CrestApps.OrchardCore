namespace CrestApps.OrchardCore.Throttling;

/// <summary>
/// Counts attempts and failures against named policies: begin-payment calls per network, declined cards, wrong codes,
/// order lookups. It knows outcomes, which the request rate limiter can't, and holds across nodes when the tenant uses a
/// shared cache and lock. Never write another attempt counter: register a policy with
/// <see cref="AttemptLimitOptions.AddPolicy"/> and call this.
/// </summary>
public interface IAttemptLimiter
{
    /// <summary>
    /// Counts one attempt against the policy and key. Refuses when the window is full or the key is blocked. Fails
    /// closed when the counter can't be reached.
    /// </summary>
    /// <param name="policyName">The registered policy.</param>
    /// <param name="key">What is counted, such as a network or a checkout. It is hashed before it is stored.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<AttemptLimitResult> AcquireAsync(string policyName, string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the state without counting, for example to decide whether to show a challenge or to refuse before work.
    /// </summary>
    /// <param name="policyName">The registered policy.</param>
    /// <param name="key">What is counted.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<AttemptLimitResult> PeekAsync(string policyName, string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Counts one failure (a decline, a wrong code). When the policy's limit is reached the key is blocked for the
    /// policy's <see cref="AttemptLimitPolicy.BlockDuration"/>.
    /// </summary>
    /// <param name="policyName">The registered policy.</param>
    /// <param name="key">What is counted.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<AttemptLimitResult> RecordFailureAsync(string policyName, string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Clears the counter, after a success for a policy that sets <see cref="AttemptLimitPolicy.ResetOnSuccess"/>.
    /// </summary>
    /// <param name="policyName">The registered policy.</param>
    /// <param name="key">What is counted.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task ResetAsync(string policyName, string key, CancellationToken cancellationToken = default);
}
