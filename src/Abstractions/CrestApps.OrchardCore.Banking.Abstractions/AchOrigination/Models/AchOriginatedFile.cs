using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Models;

/// <summary>
/// One bank file the site made. Its content, which holds full account numbers, is kept apart in the encrypted file
/// store.
/// </summary>
public sealed class AchOriginatedFile : CatalogItem
{
    /// <summary>
    /// Gets or sets the id of the originator profile the file was made with.
    /// </summary>
    public string ProfileId { get; set; }

    /// <summary>
    /// Gets or sets the profile's name when the file was made.
    /// </summary>
    public string ProfileName { get; set; }

    /// <summary>
    /// Gets or sets the business's bank account the file moves money from or to.
    /// </summary>
    public string BankAccountId { get; set; }

    /// <summary>
    /// Gets or sets the kind of record the entries belong to, which names the handler that hears of returns.
    /// </summary>
    public string OwnerKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the record the file as a whole was made for, such as a batch.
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
    /// Gets or sets the file's name.
    /// </summary>
    public string FileName { get; set; }

    /// <summary>
    /// Gets or sets the number of the file among those sent from this origin to this bank. Numbers may be skipped.
    /// </summary>
    public long Number { get; set; }

    /// <summary>
    /// Gets or sets the letter or digit that tells the files of one day apart.
    /// </summary>
    public string FileIdModifier { get; set; }

    /// <summary>
    /// Gets or sets the date written in the file, in the site's time zone.
    /// </summary>
    public DateOnly CreationDate { get; set; }

    /// <summary>
    /// Gets or sets the bank and origin the file is between, within which the modifier of a day is unique.
    /// </summary>
    public string OriginKey { get; set; }

    /// <summary>
    /// Gets or sets where the file stands.
    /// </summary>
    public AchFileStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the file's batches.
    /// </summary>
    public List<AchOriginatedBatch> Batches { get; set; } = [];

    /// <summary>
    /// Gets or sets how many entries the file has, offset entries left out.
    /// </summary>
    public int EntryCount { get; set; }

    /// <summary>
    /// Gets or sets the money the file sends out, offset entries left out.
    /// </summary>
    public decimal TotalCredits { get; set; }

    /// <summary>
    /// Gets or sets the money the file collects, offset entries left out.
    /// </summary>
    public decimal TotalDebits { get; set; }

    /// <summary>
    /// Gets or sets the entry hash of the file's control record, which the bank's receipt repeats.
    /// </summary>
    public string EntryHash { get; set; }

    /// <summary>
    /// Gets or sets the SHA-256 of the file with its account numbers blanked, so the value can't be used to guess one.
    /// </summary>
    public string ContentHash { get; set; }

    /// <summary>
    /// Gets or sets when the file was made.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets who made the file.
    /// </summary>
    public string CreatedBy { get; set; }

    /// <summary>
    /// Gets or sets when the file was sent to the bank.
    /// </summary>
    public DateTime? TransmittedUtc { get; set; }

    /// <summary>
    /// Gets or sets the person or pipeline that sent the file.
    /// </summary>
    public string TransmittedBy { get; set; }

    /// <summary>
    /// Gets or sets when a transport or data pipeline took the file to send it, or <see langword="null"/>. Until the file
    /// is sent, <see cref="TransmittedBy"/> names what took it.
    /// </summary>
    public DateTime? TransmissionStartedUtc { get; set; }

    /// <summary>
    /// Gets or sets what tells the sender that took the file from any other: only it may say what became of the file. It
    /// is <see langword="null"/> once the sending ended, whatever its outcome.
    /// </summary>
    public string ClaimToken { get; set; }

    /// <summary>
    /// Gets or sets when the file was last downloaded, or <see langword="null"/> when it was not, or when a person
    /// said since that it was not uploaded. The site can't know what became of a downloaded file, so it never sends one by
    /// itself.
    /// </summary>
    public DateTime? DownloadedUtc { get; set; }

    /// <summary>
    /// Gets or sets who downloaded the file last.
    /// </summary>
    public string DownloadedBy { get; set; }

    /// <summary>
    /// Gets or sets when the bank first sent back something about the file, which proves that it processed the file.
    /// Such a file is never sent, sent again or rejected.
    /// </summary>
    public DateTime? ProcessedUtc { get; set; }

    /// <summary>
    /// Gets or sets the reference the transport gave for the file.
    /// </summary>
    public string TransportReference { get; set; }

    /// <summary>
    /// Gets or sets when the bank's receipt was recorded.
    /// </summary>
    public DateTime? AcknowledgedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the file was recorded as rejected.
    /// </summary>
    public DateTime? RejectedUtc { get; set; }

    /// <summary>
    /// Gets or sets why the file was rejected.
    /// </summary>
    public string RejectionReason { get; set; }
}
