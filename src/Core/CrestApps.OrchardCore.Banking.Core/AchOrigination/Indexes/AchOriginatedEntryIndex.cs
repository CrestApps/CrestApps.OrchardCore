using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Indexes;

/// <summary>
/// Finds the entries of bank files by trace number, file and owner, and counts them for the return rates.
/// </summary>
public sealed class AchOriginatedEntryIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the id of the file.
    /// </summary>
    public string FileId { get; set; }

    /// <summary>
    /// Gets or sets the id of the originator profile.
    /// </summary>
    public string ProfileId { get; set; }

    /// <summary>
    /// Gets or sets the kind of record the entry belongs to.
    /// </summary>
    public string OwnerKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the record the entry belongs to.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets the kind of source whose access rules apply.
    /// </summary>
    public string SourceKind { get; set; }

    /// <summary>
    /// Gets or sets the source kind and access scope, so counts read only the entries a person may see.
    /// </summary>
    public string AccessKey { get; set; }

    /// <summary>
    /// Gets or sets the trace number.
    /// </summary>
    public string TraceNumber { get; set; }

    /// <summary>
    /// Gets or sets the bank account the entry went to.
    /// </summary>
    public string BankAccountId { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the entry collects money.
    /// </summary>
    public bool IsDebit { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the entry is a test entry.
    /// </summary>
    public bool IsPrenote { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the entry's file was rejected.
    /// </summary>
    public bool IsRejected { get; set; }

    /// <summary>
    /// Gets or sets the code the entry was returned with.
    /// </summary>
    public string ReturnCode { get; set; }

    /// <summary>
    /// Gets or sets when the entry was written.
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}
