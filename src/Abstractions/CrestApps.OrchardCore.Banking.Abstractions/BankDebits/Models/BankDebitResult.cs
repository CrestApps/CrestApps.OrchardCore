namespace CrestApps.OrchardCore.Banking.BankDebits.Models;

/// <summary>
/// The answer to a request for a debit.
/// </summary>
public sealed class BankDebitResult
{
    /// <summary>
    /// Gets or sets the debit, also when it was made earlier for the same key.
    /// </summary>
    public BankDebit Debit { get; set; }

    /// <summary>
    /// Gets or sets whether the key had a debit already.
    /// </summary>
    public bool AlreadyExisted { get; set; }

    /// <summary>
    /// Gets or sets why there is no debit.
    /// </summary>
    public IReadOnlyList<string> Errors { get; set; } = [];

    /// <summary>
    /// Gets or sets what the refusal is about, so the caller knows whether another account or authorization would help.
    /// </summary>
    public BankDebitFailure Failure { get; set; }

    /// <summary>
    /// Gets or sets the ID of the authorization to correct when the failure is
    /// <see cref="BankDebitFailure.AuthorizationMismatch"/>, or <see langword="null"/>.
    /// </summary>
    public string AuthorizationId { get; set; }

    /// <summary>
    /// Gets or sets whether something else is changing the same records, so asking again in a moment can succeed. No debit
    /// was made.
    /// </summary>
    public bool IsBusy { get; set; }

    /// <summary>
    /// Gets whether there is a debit for the request.
    /// </summary>
    public bool Succeeded
        => Debit is not null && Errors.Count == 0;
}
