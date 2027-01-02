namespace CrestApps.OrchardCore.Accounts.Models;

/// <summary>
/// The health of an account for one viewer: the weighted average of the signals present, from data the viewer may see.
/// </summary>
public sealed class AccountHealth
{
    /// <summary>
    /// Gets the score from 0 to 100, or <see langword="null"/> when no signal is present.
    /// </summary>
    public int? Score { get; init; }

    /// <summary>
    /// Gets the signals the score was worked out from.
    /// </summary>
    public IReadOnlyList<AccountHealthSignal> Signals { get; init; } = [];
}
