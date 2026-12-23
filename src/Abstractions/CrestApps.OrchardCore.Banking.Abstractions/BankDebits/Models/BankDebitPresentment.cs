namespace CrestApps.OrchardCore.Banking.BankDebits.Models;

/// <summary>
/// One time a debit is presented to the bank. Each has an entry of its own in a bank file, so the bank's answer names one.
/// </summary>
public sealed class BankDebitPresentment
{
    /// <summary>
    /// Gets or sets the identifier of the entry's owner in ACH Origination, which never lets one be sent twice.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets the bank file it is in.
    /// </summary>
    public string FileId { get; set; }

    /// <summary>
    /// Gets or sets the trace number.
    /// </summary>
    public string TraceNumber { get; set; }

    /// <summary>
    /// Gets or sets the day the bank file asks the money to move.
    /// </summary>
    public DateOnly? EffectiveDate { get; set; }

    /// <summary>
    /// Gets or sets when it was put in the file, in UTC.
    /// </summary>
    public DateTime? BatchedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the file was sent, in UTC.
    /// </summary>
    public DateTime? TransmittedUtc { get; set; }

    /// <summary>
    /// Gets or sets the day the clearing time is over.
    /// </summary>
    public DateOnly? ClearsOn { get; set; }

    /// <summary>
    /// Gets or sets the bank's return code.
    /// </summary>
    public string ReturnCode { get; set; }

    /// <summary>
    /// Gets or sets when the return was applied, in UTC.
    /// </summary>
    public DateTime? ReturnedUtc { get; set; }
}
