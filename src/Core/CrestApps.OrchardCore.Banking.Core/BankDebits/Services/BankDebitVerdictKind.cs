namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Services;

/// <summary>
/// What becomes of a debit that may not be made now.
/// </summary>
public enum BankDebitVerdictKind
{
    /// <summary>
    /// It is never made.
    /// </summary>
    Ends,

    /// <summary>
    /// It may be made another time, so it waits.
    /// </summary>
    Waits,

    /// <summary>
    /// It may be made, and not by the file it is in.
    /// </summary>
    NeedsNewFile,
}
