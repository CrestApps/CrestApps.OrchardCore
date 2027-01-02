namespace CrestApps.OrchardCore.Learning.Moodle.SitePackages;

/// <summary>
/// The names and sizes of the package format. <c>docs/engineering/learning/moodle-site-package.md</c> describes it.
/// </summary>
public static class SitePackageFormat
{
    /// <summary>
    /// The name of the format, which every manifest carries.
    /// </summary>
    public const string Name = "crestapps-moodle-site";

    /// <summary>
    /// The newest version of the format this code writes and reads.
    /// </summary>
    public const int Version = 1;

    /// <summary>
    /// The end of the name of a manifest.
    /// </summary>
    public const string ManifestExtension = ".moodle.json";

    /// <summary>
    /// The end of the name of a volume.
    /// </summary>
    public const string VolumeExtension = ".moodle.vol";

    /// <summary>
    /// The largest volume, in bytes.
    /// </summary>
    public const long MaximumVolumeSize = 1024L * 1024 * 1024;

    /// <summary>
    /// The smallest volume a person can ask for, in bytes.
    /// </summary>
    public const long MinimumVolumeSize = 1024 * 1024;

    /// <summary>
    /// The largest manifest, in bytes.
    /// </summary>
    public const int MaximumManifestSize = 16 * 1024 * 1024;

    /// <summary>
    /// The folder of the rows, one file for each table.
    /// </summary>
    public const string RecordsFolder = "records";

    /// <summary>
    /// The folder of the course backups.
    /// </summary>
    public const string CoursesFolder = "courses";

    /// <summary>
    /// The folder of the files, by their hash.
    /// </summary>
    public const string FilesFolder = "files";

    // A whole number of these fits into every encrypted volume, each followed by its tag.
    internal const int ChunkSize = 256 * 1024;
    internal const int TagSize = 16;
    internal const int SaltSize = 16;

    /// <summary>
    /// Gets the name of the part with the rows of a table.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <returns>The name.</returns>
    public static string GetRecordsPart(string table)
        => $"{RecordsFolder}/{table}.jsonl";

    /// <summary>
    /// Gets the name of the part with the backup of a course.
    /// </summary>
    /// <param name="courseId">The course in Moodle.</param>
    /// <returns>The name.</returns>
    public static string GetCoursePart(string courseId)
        => $"{CoursesFolder}/{courseId}.mbz";

    /// <summary>
    /// Gets the name of the part with a file.
    /// </summary>
    /// <param name="contentHash">The SHA-1 Moodle names the file by.</param>
    /// <returns>The name.</returns>
    public static string GetFilePart(string contentHash)
    {
        ArgumentException.ThrowIfNullOrEmpty(contentHash);

        return $"{FilesFolder}/{contentHash[..2]}/{contentHash}";
    }

    /// <summary>
    /// Gets whether a text is a hash Moodle names a file by, and so safe in a path.
    /// </summary>
    /// <param name="contentHash">The text.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public static bool IsContentHash(string contentHash)
        => contentHash is { Length: 40 } && contentHash.All(char.IsAsciiHexDigitLower);
}
