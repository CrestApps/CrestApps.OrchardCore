namespace CrestApps.OrchardCore.Banking.AchOrigination.Models;

/// <summary>
/// The entries to write to a new bank file.
/// </summary>
public sealed class AchFileCreateRequest
{
    /// <summary>
    /// Gets or sets the originator the file is sent by.
    /// </summary>
    public AchOriginatorProfile Profile { get; set; }

    /// <summary>
    /// Gets or sets the kind of record the entries belong to, the <c>OwnerKind</c> of the handler that hears of returns.
    /// </summary>
    public string OwnerKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the record the whole file is made for, such as a batch. Asking again for the same record
    /// gives the same file.
    /// </summary>
    public string GroupId { get; set; }

    /// <summary>
    /// Gets or sets the kind of source whose access rules decide who may see the file, or <see langword="null"/>.
    /// </summary>
    public string SourceKind { get; set; }

    /// <summary>
    /// Gets or sets the access scope within the source kind, or <see langword="null"/>.
    /// </summary>
    public string AccessScope { get; set; }

    /// <summary>
    /// Gets or sets why the account numbers are read, which the Audit Trail keeps.
    /// </summary>
    public string RevealReason { get; set; }

    /// <summary>
    /// Gets or sets how many files of today the caller knows of, those sent before files were recorded included. The new
    /// file's modifier comes after theirs.
    /// </summary>
    public int KnownFilesToday { get; set; }

    /// <summary>
    /// Gets or sets the batches.
    /// </summary>
    public IList<AchFileCreateBatch> Batches { get; set; } = [];
}
