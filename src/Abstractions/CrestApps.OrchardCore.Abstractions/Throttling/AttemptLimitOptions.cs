namespace CrestApps.OrchardCore.Throttling;

/// <summary>
/// The registered attempt policies. Code registers each with its defaults; the shell configuration section
/// <c>CrestApps_Throttling:AttemptPolicies</c> overrides any of them by name, without a deployment.
/// </summary>
public sealed class AttemptLimitOptions
{
    /// <summary>
    /// The configuration section that overrides policies by name.
    /// </summary>
    public const string SectionName = "CrestApps_Throttling:AttemptPolicies";

    /// <summary>
    /// Gets the policies by name.
    /// </summary>
    public IDictionary<string, AttemptLimitPolicy> Policies { get; } = new Dictionary<string, AttemptLimitPolicy>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Registers a policy, or replaces the one with the same name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="permitLimit">How many attempts a key may have in a window; zero or less disables it.</param>
    /// <param name="window">The window.</param>
    /// <param name="blockDuration">How long a key that reached the limit stays blocked.</param>
    /// <param name="resetOnSuccess">Whether a success clears the counter.</param>
    public AttemptLimitOptions AddPolicy(string name, int permitLimit, TimeSpan window, TimeSpan blockDuration = default, bool resetOnSuccess = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (permitLimit > 0 && window <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(window), window, "An attempt policy that limits needs a window longer than zero.");
        }

        Policies[name] = new AttemptLimitPolicy
        {
            Name = name,
            PermitLimit = permitLimit,
            Window = window,
            BlockDuration = blockDuration,
            ResetOnSuccess = resetOnSuccess,
        };

        return this;
    }
}
