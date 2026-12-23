using CrestApps.OrchardCore.Banking.BankDebits.Models;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Services;

/// <summary>
/// Whether money may be taken from an account now.
/// </summary>
/// <param name="Reason">Why not, or <see langword="null"/> when it may.</param>
/// <param name="Failure">What the reason is about.</param>
/// <param name="AuthorizationId">The authorization staff have to correct, or <see langword="null"/>.</param>
public readonly record struct BankDebitVerdict(string Reason, BankDebitFailure Failure, string AuthorizationId = null)
{
    /// <summary>
    /// The verdict that allows the debit.
    /// </summary>
    public static readonly BankDebitVerdict Allowed;

    /// <summary>
    /// Gets what becomes of a debit that may not be made now.
    /// </summary>
    public BankDebitVerdictKind Kind { get; init; }

    /// <summary>
    /// Gets whether the debit is allowed.
    /// </summary>
    public bool IsAllowed
        => Reason is null;
}
