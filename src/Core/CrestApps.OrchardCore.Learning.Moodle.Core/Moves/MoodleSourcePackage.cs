using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.SitePackages;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// A package the exporter wrote of a whole Moodle site, as much of it as has arrived.
/// </summary>
public sealed class MoodleSourcePackage
{
    /// <summary>
    /// Gets or sets the id the exporter gave it.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets when the exporter read the records of Moodle, in UTC.
    /// </summary>
    public DateTime SnapshotUtc { get; set; }

    /// <summary>
    /// Gets or sets when its manifest was added, in UTC.
    /// </summary>
    public DateTime AddedUtc { get; set; }

    /// <summary>
    /// Gets or sets the release of Moodle it was made from.
    /// </summary>
    public string Release { get; set; }

    /// <summary>
    /// Gets or sets how many courses it has the content of.
    /// </summary>
    public int CourseCount { get; set; }

    /// <summary>
    /// Gets or sets the key its manifest is stored under.
    /// </summary>
    public string ManifestKey { get; set; }

    /// <summary>
    /// Gets or sets the ids of the earlier packages that have files this one names and doesn't repeat.
    /// </summary>
    public IList<string> BasedOn { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the exporter encrypted it, so that it can't be read without its passphrase.
    /// </summary>
    public bool IsEncrypted { get; set; }

    /// <summary>
    /// Gets or sets whether it has the hashes of the passwords.
    /// </summary>
    public bool HasPasswords { get; set; }

    /// <summary>
    /// Gets or sets its passphrase, protected with the keys of the site.
    /// </summary>
    public string ProtectedPassphrase { get; set; }

    /// <summary>
    /// Gets or sets whether its volumes are in the folder of the server that the host's configuration names. They are
    /// read there, and never deleted by the site.
    /// </summary>
    public bool IsOnServer { get; set; }

    /// <summary>
    /// Gets or sets its volumes, in their order.
    /// </summary>
    public IList<MoodleSourceVolume> Volumes { get; set; } = [];

    /// <summary>
    /// Makes the record of a package from its manifest.
    /// </summary>
    /// <param name="manifest">The manifest.</param>
    /// <returns>The package, without any of its volumes.</returns>
    public static MoodleSourcePackage From(SitePackageManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);

        return new MoodleSourcePackage
        {
            Id = manifest.PackageId,
            SnapshotUtc = manifest.SnapshotUtc,
            Release = manifest.Site.Release,
            CourseCount = manifest.Courses.Count(course => course.Size > 0),
            BasedOn = [.. manifest.BasedOn],
            IsEncrypted = manifest.Encryption is not null,
            HasPasswords = manifest.HasPasswords,
            Volumes = [.. manifest.Volumes.Select(volume => new MoodleSourceVolume { Name = volume.Name, Size = volume.Size, Hash = volume.Sha256 })],
        };
    }

    /// <summary>
    /// Gets the key of the Moodle site a package was made from, as course backups of the same site give it.
    /// </summary>
    /// <param name="manifest">The manifest of the package.</param>
    /// <returns>The key.</returns>
    public static string GetSiteKey(SitePackageManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);

        return MoodleBackupHead.GetSiteKey(manifest.Site.IdentifierHash);
    }

    /// <summary>
    /// Gets whether all of its volumes are here.
    /// </summary>
    /// <returns><see langword="true"/> when none is missing.</returns>
    public bool IsComplete()
        => IsOnServer || Volumes.All(volume => volume.StorageKey is not null);

    /// <summary>
    /// Gets whether its passphrase is still to be given.
    /// </summary>
    /// <returns><see langword="true"/> when it can't be read yet for want of it.</returns>
    public bool NeedsPassphrase()
        => IsEncrypted && string.IsNullOrEmpty(ProtectedPassphrase);

    /// <summary>
    /// Gets whether a run can read it.
    /// </summary>
    /// <returns><see langword="true"/> when it is complete and its passphrase, if it has one, is known.</returns>
    public bool IsUsable()
        => IsComplete() && !NeedsPassphrase();
}
