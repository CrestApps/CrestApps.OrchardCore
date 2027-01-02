namespace CrestApps.OrchardCore.Accounts.Models;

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
