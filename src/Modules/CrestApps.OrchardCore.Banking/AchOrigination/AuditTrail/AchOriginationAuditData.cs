namespace CrestApps.OrchardCore.Banking.AchOrigination.AuditTrail;

/// <summary>
/// What the Audit Trail keeps of a change to an ACH file, a return or a notice of change: never an account number.
/// </summary>
public sealed class AchOriginationAuditData
{
    /// <summary>
    /// Gets or sets the file's id.
    /// </summary>
    public string FileId { get; set; }

    /// <summary>
    /// Gets or sets the file's name.
    /// </summary>
    public string FileName { get; set; }

    /// <summary>
    /// Gets or sets the originator's name.
    /// </summary>
    public string Originator { get; set; }

    /// <summary>
    /// Gets or sets how many entries the file holds.
    /// </summary>
    public int? EntryCount { get; set; }

    /// <summary>
    /// Gets or sets what the file or the entry pays.
    /// </summary>
    public decimal? Credits { get; set; }

    /// <summary>
    /// Gets or sets what the file or the entry collects.
    /// </summary>
    public decimal? Debits { get; set; }

    /// <summary>
    /// Gets or sets the SHA-256 hash of the file with its account numbers left out.
    /// </summary>
    public string ContentHash { get; set; }

    /// <summary>
    /// Gets or sets the trace number a return or a notice names.
    /// </summary>
    public string TraceNumber { get; set; }

    /// <summary>
    /// Gets or sets the return or change code.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets the kind of return.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the status the file or the return has now.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets the ids of the payments a person said were not returned.
    /// </summary>
    public IReadOnlyList<string> NotReturned { get; set; }

    /// <summary>
    /// Gets or sets why, when the site or a person said.
    /// </summary>
    public string Note { get; set; }
}
