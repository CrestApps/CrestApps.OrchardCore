using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Indexes;

/// <summary>
/// Finds bank files by originator, status, the record they were made for, and the origin, day and modifier that tell
/// them apart at the bank.
/// </summary>
public sealed class AchOriginatedFileIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the id of the originator profile.
    /// </summary>
    public string ProfileId { get; set; }

    /// <summary>
    /// Gets or sets the kind of record the entries belong to.
    /// </summary>
    public string OwnerKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the record the file was made for.
    /// </summary>
    public string GroupId { get; set; }

    /// <summary>
    /// Gets or sets the kind of source whose access rules apply.
    /// </summary>
    public string SourceKind { get; set; }

    /// <summary>
    /// Gets or sets the source kind and access scope, so lists read only the files a person may see.
    /// </summary>
    public string AccessKey { get; set; }

    /// <summary>
    /// Gets or sets the status.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets the file's name.
    /// </summary>
    public string FileName { get; set; }

    /// <summary>
    /// Gets or sets the bank and origin the file is between.
    /// </summary>
    public string OriginKey { get; set; }

    /// <summary>
    /// Gets or sets the date written in the file, as year-month-day text: a day has no time zone to convert.
    /// </summary>
    public string CreationDate { get; set; }

    /// <summary>
    /// Gets or sets the hash of the file.
    /// </summary>
    public string ContentHash { get; set; }

    /// <summary>
    /// Gets or sets when the file was made.
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}
