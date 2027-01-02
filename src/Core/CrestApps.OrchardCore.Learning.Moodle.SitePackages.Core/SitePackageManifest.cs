using System.Text.Json;

namespace CrestApps.OrchardCore.Learning.Moodle.SitePackages;

/// <summary>
/// What a package says of itself. It is a file of its own, is written last, and holds nothing about people.
/// </summary>
public sealed class SitePackageManifest
{
    /// <summary>
    /// Gets or sets the name of the format, <see cref="SitePackageFormat.Name"/>.
    /// </summary>
    public string Format { get; set; }

    /// <summary>
    /// Gets or sets the version of the format.
    /// </summary>
    public int Version { get; set; }

    /// <summary>
    /// Gets or sets the id of the package.
    /// </summary>
    public string PackageId { get; set; }

    /// <summary>
    /// Gets or sets the version of the program that made the package.
    /// </summary>
    public string Exporter { get; set; }

    /// <summary>
    /// Gets or sets when the rows were read. All of them are from this moment.
    /// </summary>
    public DateTime SnapshotUtc { get; set; }

    /// <summary>
    /// Gets or sets the Moodle site.
    /// </summary>
    public SitePackageSite Site { get; set; }

    /// <summary>
    /// Gets or sets whether the rows of people have the hashes of their passwords.
    /// </summary>
    public bool HasPasswords { get; set; }

    /// <summary>
    /// Gets or sets the day people who did not sign in since were left out, or <see langword="null"/>.
    /// </summary>
    public DateTime? ActiveSinceUtc { get; set; }

    /// <summary>
    /// Gets or sets whether courses of the site were left out with everything in them, so a record that is missing may
    /// still be in Moodle.
    /// </summary>
    public bool LeavesCoursesOut { get; set; }

    /// <summary>
    /// Gets or sets the tables, by their name without prefix.
    /// </summary>
    public IDictionary<string, SitePackageTable> Tables { get; set; } = new SortedDictionary<string, SitePackageTable>(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets the tables the exporter looked for and did not find, such as the ones of a plug-in.
    /// </summary>
    public IList<string> MissingTables { get; set; } = [];

    /// <summary>
    /// Gets or sets the courses the package has a backup of.
    /// </summary>
    public IList<SitePackageCourse> Courses { get; set; } = [];

    /// <summary>
    /// Gets or sets the files.
    /// </summary>
    public SitePackageFiles Files { get; set; } = new();

    /// <summary>
    /// Gets or sets the earlier packages that hold the files this one left out, the newest first.
    /// </summary>
    public IList<string> BasedOn { get; set; } = [];

    /// <summary>
    /// Gets or sets how the volumes are encrypted, or <see langword="null"/>.
    /// </summary>
    public SitePackageEncryption Encryption { get; set; }

    /// <summary>
    /// Gets or sets the volumes, in their order.
    /// </summary>
    public IList<SitePackageVolume> Volumes { get; set; } = [];

    /// <summary>
    /// Writes the manifest as a file holds it.
    /// </summary>
    /// <returns>The JSON.</returns>
    public byte[] ToJson()
        => JsonSerializer.SerializeToUtf8Bytes(this, SitePackageJson.Readable.SitePackageManifest);
}
