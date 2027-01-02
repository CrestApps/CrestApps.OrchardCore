namespace CrestApps.OrchardCore.DncRegistry.RegistryFiles.Models;

/// <summary>
/// A file downloaded from a national do-not-call registry and uploaded to the site.
/// </summary>
public sealed class RegistryFile
{
    /// <summary>
    /// Gets or sets the file's id.
    /// </summary>
    public string ItemId { get; set; }

    /// <summary>
    /// Gets or sets the country whose registry it is from, such as <c>US</c>.
    /// </summary>
    public string Country { get; set; }

    /// <summary>
    /// Gets or sets what it holds.
    /// </summary>
    public RegistryFileKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the day it was downloaded from the registry. The law counts a copy's age from this day.
    /// </summary>
    public DateOnly DownloadedOn { get; set; }

    /// <summary>
    /// Gets or sets the area codes the site subscribed to; empty takes them from the numbers in the file.
    /// </summary>
    public string[] AreaCodes { get; set; } = [];

    /// <summary>
    /// Gets or sets the number of records the registry says it holds, when known.
    /// </summary>
    public long? ExpectedRecords { get; set; }

    /// <summary>
    /// Gets or sets the name of the uploaded file.
    /// </summary>
    public string FileName { get; set; }

    /// <summary>
    /// Gets or sets the name it is stored under until it is read; the stored file is deleted then.
    /// </summary>
    public string StoredFileName { get; set; }

    /// <summary>
    /// Gets or sets where it is on its way into the copy.
    /// </summary>
    public RegistryFileStatus Status { get; set; }

    /// <summary>
    /// Gets or sets why it can't be used.
    /// </summary>
    public RegistryFileProblem Problem { get; set; }

    /// <summary>
    /// Gets or sets the line the problem is on.
    /// </summary>
    public long? ProblemLine { get; set; }

    /// <summary>
    /// Gets or sets the number of records in it.
    /// </summary>
    public long Records { get; set; }

    /// <summary>
    /// Gets or sets how often reading it stopped on an error.
    /// </summary>
    public int FailedAttempts { get; set; }

    /// <summary>
    /// Gets or sets when it was uploaded.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when its status last changed.
    /// </summary>
    public DateTime ModifiedUtc { get; set; }
}
