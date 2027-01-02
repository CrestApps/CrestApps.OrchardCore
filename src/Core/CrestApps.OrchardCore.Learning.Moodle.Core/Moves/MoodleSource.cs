using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// The course backups of one Moodle site that were uploaded together, which runs read.
/// </summary>
public sealed class MoodleSource : CatalogItem
{
    /// <summary>
    /// Gets or sets the title, which is the address of the Moodle site until a person changes it.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the key of the Moodle site. It is empty until the first backup is read.
    /// </summary>
    public string SiteKey { get; set; }

    /// <summary>
    /// Gets or sets the address of the Moodle site.
    /// </summary>
    public string WwwRoot { get; set; }

    /// <summary>
    /// Gets or sets the Moodle release.
    /// </summary>
    public string Release { get; set; }

    /// <summary>
    /// Gets or sets the backups.
    /// </summary>
    public IList<MoodleSourceFile> Files { get; set; } = [];

    /// <summary>
    /// Gets or sets the packages of the whole site. A move has either these or course backups.
    /// </summary>
    public IList<MoodleSourcePackage> Packages { get; set; } = [];

    /// <summary>
    /// Gets or sets the peppers of the Moodle site, each protected by the keys of this site: secrets Moodle added to the
    /// passwords before it hashed them. They go with the packages.
    /// </summary>
    public IList<string> ProtectedPeppers { get; set; } = [];

    /// <summary>
    /// Gets or sets when the backups and packages were deleted because nobody used them any more, in UTC.
    /// </summary>
    public DateTime? FilesDeletedUtc { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who made it.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets when it was made.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when a backup was last added or removed.
    /// </summary>
    public DateTime ModifiedUtc { get; set; }

    /// <summary>
    /// Gets the Moodle site as the ledger names it.
    /// </summary>
    /// <returns>The source system, or <see langword="null"/> before the first backup is read.</returns>
    public string GetSourceSystem()
        => GetSourceSystem(SiteKey);

    /// <summary>
    /// Gets a Moodle site as the ledger names it.
    /// </summary>
    /// <param name="siteKey">The key of the site.</param>
    /// <returns>The source system, or <see langword="null"/> without a key.</returns>
    public static string GetSourceSystem(string siteKey)
        => string.IsNullOrEmpty(siteKey) ? null : MoodleConstants.Importer + "/" + siteKey;

    /// <summary>
    /// Gets the package a run reads: the newest of those that can be read.
    /// </summary>
    /// <returns>The package, or <see langword="null"/> when there is none.</returns>
    public MoodleSourcePackage GetPackage()
        => Packages.Where(package => package.IsUsable()).MaxBy(package => package.SnapshotUtc);

    /// <summary>
    /// Gets whether there is anything a run can read.
    /// </summary>
    /// <returns><see langword="true"/> with a course backup or a package that can be read.</returns>
    public bool HasRecords()
        => Files.Count > 0 || GetPackage() is not null;

    /// <summary>
    /// Counts the courses a run can read.
    /// </summary>
    /// <returns>The number of courses.</returns>
    public int CountCourses()
        => GetPackage()?.CourseCount ?? Files.Count;
}
