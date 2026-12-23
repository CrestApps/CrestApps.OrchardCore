namespace CrestApps.OrchardCore.Banking.BankDebits.Models;

/// <summary>
/// What the holder of an account may know about its check: never the amounts.
/// </summary>
/// <param name="Status">Where it stands.</param>
/// <param name="TriesLeft">How often the amounts may still be reported.</param>
/// <param name="ExpiresUtc">When the time to report them ends, in UTC.</param>
public sealed record BankAccountCheckState(BankAccountCheckStatus Status, int TriesLeft, DateTime? ExpiresUtc)
{
    /// <summary>
    /// Gets whether the amounts can be reported now.
    /// </summary>
    public bool CanConfirm
        => Status == BankAccountCheckStatus.Sent && TriesLeft > 0;
}
