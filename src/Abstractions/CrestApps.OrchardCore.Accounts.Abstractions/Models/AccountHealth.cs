namespace CrestApps.OrchardCore.Accounts.Models;

/// <summary>
/// One measure of how an account is doing, from 0 (bad) to 100 (good), with why, such as "3 tickets open".
/// </summary>
/// <param name="Key">The signal's key, unique among the signals, such as <c>tickets.open</c>; its weight is kept by it.</param>
/// <param name="Name">The signal's name, as shown on the health card.</param>
/// <param name="Score">The score, from 0 to 100.</param>
/// <param name="Reason">Why the score is what it is.</param>
public sealed record AccountHealthSignal(string Key, string Name, int Score, string Reason);

/// <summary>
/// A signal a provider can give, for the weights under Settings > Accounts.
/// </summary>
/// <param name="Key">The signal's key.</param>
/// <param name="Name">The signal's name.</param>
public sealed record AccountHealthSignalDescriptor(string Key, string Name);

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

/// <summary>
/// The weights of the account health signals, under Settings > Accounts. A signal without a weight has
/// <see cref="DefaultWeight"/>; a weight of 0 leaves the signal out of the score.
/// </summary>
public sealed class AccountHealthSettings
{
    /// <summary>
    /// The weight of a signal no one set: every signal counts the same by default.
    /// </summary>
    public const int DefaultWeight = 1;

    /// <summary>
    /// The highest weight a signal can have.
    /// </summary>
    public const int MaxWeight = 10;

    /// <summary>
    /// Gets or sets the weight of each signal, by its key.
    /// </summary>
    public Dictionary<string, int> Weights { get; set; } = [];
}
