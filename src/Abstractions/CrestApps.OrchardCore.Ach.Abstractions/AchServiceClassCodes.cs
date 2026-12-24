namespace CrestApps.OrchardCore.Ach;

/// <summary>
/// The service class codes of a batch: whether it holds credits, debits or both.
/// </summary>
public static class AchServiceClassCodes
{
    /// <summary>
    /// Credits and debits, such as credits with an offset debit of the originator's account.
    /// </summary>
    public const string Mixed = "200";

    /// <summary>
    /// Credits only.
    /// </summary>
    public const string CreditsOnly = "220";

    /// <summary>
    /// Debits only.
    /// </summary>
    public const string DebitsOnly = "225";

    /// <summary>
    /// Returns the service class code of a batch from what it holds.
    /// </summary>
    /// <param name="hasCredits">Whether the batch holds a credit, a credit prenote included.</param>
    /// <param name="hasDebits">Whether the batch holds a debit, a debit prenote included.</param>
    /// <returns>200 for both, 225 for debits only, 220 otherwise.</returns>
    public static string For(bool hasCredits, bool hasDebits)
        => hasCredits && hasDebits
            ? Mixed
            : hasDebits
                ? DebitsOnly
                : CreditsOnly;
}
