using CrestApps.OrchardCore.SourceAccess;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Models;

/// <summary>
/// A file of returns and notices of change to import.
/// </summary>
public sealed class AchReturnImportRequest
{
    /// <summary>
    /// Gets or sets the file, in the Nacha format.
    /// </summary>
    public string Content { get; set; }

    /// <summary>
    /// Gets or sets the file's name.
    /// </summary>
    public string FileName { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether notices of change are applied to the bank accounts at once instead of
    /// waiting for a person. Only a caller that may change bank accounts sets it.
    /// </summary>
    public bool ApplyNotices { get; set; }

    /// <summary>
    /// Gets or sets the sources the person may act on. A return of another source reads as one the site doesn't have.
    /// </summary>
    public SourceAccessFilter Access { get; set; } = SourceAccessFilter.Unrestricted;
}
