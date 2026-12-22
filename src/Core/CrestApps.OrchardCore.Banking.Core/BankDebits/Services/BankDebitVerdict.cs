using CrestApps.OrchardCore.Banking.BankDebits.Models;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Services;

/// <summary>
/// Whether money may be taken from an account now.
/// </summary>
/// <param name="Reason">Why not, or <see langword="null"/> when it may.</param>
/// <param name="Failure">What the reason is about.</param>
public readonly record struct BankDebitVerdict(string Reason, BankDebitFailure Failure)
{
    /// <summary>
    /// The verdict that allows the debit.
    /// </summary>
    public static readonly BankDebitVerdict Allowed;

    /// <summary>
    /// Gets whether the debit is allowed.
    /// </summary>
    public bool IsAllowed
        => Reason is null;
}
