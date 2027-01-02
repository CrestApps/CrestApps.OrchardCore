using CrestApps.OrchardCore.Learning.Packages.Models;

namespace CrestApps.OrchardCore.Learning.Packages.Services;

/// <summary>
/// What <see cref="IPackageStateImporter"/> did.
/// </summary>
public sealed class PackageStateImportResult
{
    /// <summary>
    /// Gets or sets the stored state, or <see langword="null"/> when it was refused.
    /// </summary>
    public PackageRuntimeState State { get; set; }

    /// <summary>
    /// Gets or sets whether the state is a new one.
    /// </summary>
    public bool Created { get; set; }

    /// <summary>
    /// Gets or sets why it was refused.
    /// </summary>
    public PackageStateImportError Error { get; set; }

    /// <summary>
    /// Gets or sets the name of the value that is outside the standard, or <see langword="null"/>.
    /// </summary>
    public string InvalidValue { get; set; }
}
