namespace CrestApps.OrchardCore.Learning.Packages.Services;

/// <summary>
/// Why <see cref="IPackageStateImporter"/> refused a state.
/// </summary>
public enum PackageStateImportError
{
    /// <summary>
    /// It was written.
    /// </summary>
    None,

    /// <summary>
    /// It names no enrollment or no package.
    /// </summary>
    Incomplete,

    /// <summary>
    /// The enrollment isn't the learner's in that course.
    /// </summary>
    WrongEnrollment,

    /// <summary>
    /// A value is outside the standard of the package.
    /// </summary>
    InvalidValue,
}
