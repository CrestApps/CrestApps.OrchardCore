namespace CrestApps.OrchardCore.Banking.BankDebits.AuditTrail;

/// <summary>
/// What the Audit Trail keeps of a change of a bank debit. The account is named by its last digits only.
/// </summary>
public sealed class BankDebitAuditData
{
    /// <summary>
    /// Gets or sets the debit.
    /// </summary>
    public string DebitId { get; set; }

    /// <summary>
    /// Gets or sets the payer's name.
    /// </summary>
    public string PayerName { get; set; }

    /// <summary>
    /// Gets or sets the amount.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the currency.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the last digits of the account number.
    /// </summary>
    public string AccountLastFour { get; set; }

    /// <summary>
    /// Gets or sets the payment authorization.
    /// </summary>
    public string AuthorizationId { get; set; }

    /// <summary>
    /// Gets or sets the kind of the record it pays.
    /// </summary>
    public string SourceKind { get; set; }

    /// <summary>
    /// Gets or sets the record it pays.
    /// </summary>
    public string SourceId { get; set; }

    /// <summary>
    /// Gets or sets where it stands.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets the bank file.
    /// </summary>
    public string FileId { get; set; }

    /// <summary>
    /// Gets or sets the trace number.
    /// </summary>
    public string TraceNumber { get; set; }

    /// <summary>
    /// Gets or sets the bank's return code.
    /// </summary>
    public string ReturnCode { get; set; }

    /// <summary>
    /// Gets or sets the reason or the note of the review.
    /// </summary>
    public string Note { get; set; }
}
