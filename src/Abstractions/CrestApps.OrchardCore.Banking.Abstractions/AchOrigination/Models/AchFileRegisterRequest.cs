namespace CrestApps.OrchardCore.Banking.AchOrigination.Models;

/// <summary>
/// A bank file made before files were recorded, to record it as it is.
/// </summary>
public sealed class AchFileRegisterRequest
{
    /// <summary>
    /// Gets or sets the kind of record the entries belong to.
    /// </summary>
    public string OwnerKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the record the file was made for.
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
    /// Gets or sets the originator that sends from the file's bank account now, or <see langword="null"/>.
    /// </summary>
    public AchOriginatorProfile Profile { get; set; }

    /// <summary>
    /// Gets or sets the id of the business's bank account the file moves money from or to.
    /// </summary>
    public string BankAccountId { get; set; }

    /// <summary>
    /// Gets or sets the name of the bank account, shown when there is no originator.
    /// </summary>
    public string BankAccountName { get; set; }

    /// <summary>
    /// Gets or sets the file's name.
    /// </summary>
    public string FileName { get; set; }

    /// <summary>
    /// Gets or sets the file's content.
    /// </summary>
    public byte[] Content { get; set; }

    /// <summary>
    /// Gets or sets when the file was made.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets who made the file.
    /// </summary>
    public string CreatedBy { get; set; }

    /// <summary>
    /// Gets or sets the payments of the file, each with its record, trace number, amount, name and bank account, and the
    /// code it was returned with, if any. The rest is read from the file.
    /// </summary>
    public IList<AchOriginatedEntry> Entries { get; set; } = [];
}
