namespace CrestApps.OrchardCore.Learning.Moodle.SitePackages;

/// <summary>
/// The codes of why a package is refused.
/// </summary>
public static class SitePackageErrors
{
    /// <summary>
    /// The file is not the manifest of a package.
    /// </summary>
    public const string NotAManifest = "PackageNotAManifest";

    /// <summary>
    /// A newer exporter made the package. The detail is its version.
    /// </summary>
    public const string NewerVersion = "PackageNewerVersion";

    /// <summary>
    /// A volume of the manifest is not there. The detail is its name.
    /// </summary>
    public const string VolumeMissing = "PackageVolumeMissing";

    /// <summary>
    /// A file is not a volume of the package. The detail is its name.
    /// </summary>
    public const string VolumeUnknown = "PackageVolumeUnknown";

    /// <summary>
    /// A volume has the name of another one. The detail is the name it should have.
    /// </summary>
    public const string VolumeMisplaced = "PackageVolumeMisplaced";

    /// <summary>
    /// A volume is shorter than it was. The detail is its name.
    /// </summary>
    public const string VolumeTruncated = "PackageVolumeTruncated";

    /// <summary>
    /// A volume is larger than it was, or larger than a volume may be. The detail is its name.
    /// </summary>
    public const string VolumeTooLarge = "PackageVolumeTooLarge";

    /// <summary>
    /// The content of a volume is not what was written. The detail is its name.
    /// </summary>
    public const string VolumeAltered = "PackageVolumeAltered";

    /// <summary>
    /// The package is encrypted and no passphrase was given.
    /// </summary>
    public const string PassphraseMissing = "PackagePassphraseMissing";

    /// <summary>
    /// The passphrase is not the one the package was made with.
    /// </summary>
    public const string PassphraseWrong = "PackagePassphraseWrong";

    /// <summary>
    /// A part the manifest names is not in the package. The detail is the part.
    /// </summary>
    public const string PartMissing = "PackagePartMissing";

    /// <summary>
    /// The package has only the files that are new since another one, which is not there. The detail is its id.
    /// </summary>
    public const string EarlierPackageMissing = "PackageEarlierMissing";
}
