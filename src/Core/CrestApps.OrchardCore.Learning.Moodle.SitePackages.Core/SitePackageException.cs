namespace CrestApps.OrchardCore.Learning.Moodle.SitePackages;

/// <summary>
/// Says that the volumes of a package can't be read, while they are read.
/// </summary>
public sealed class SitePackageException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SitePackageException"/> class.
    /// </summary>
    /// <param name="error">One of <see cref="SitePackageErrors"/>.</param>
    /// <param name="detail">What the error is about.</param>
    public SitePackageException(string error, string detail)
        : base($"{error}: {detail}")
    {
        Error = error;
        Detail = detail;
    }

    /// <summary>
    /// Gets the code, one of <see cref="SitePackageErrors"/>.
    /// </summary>
    public string Error { get; }

    /// <summary>
    /// Gets what the error is about, such as the name of a volume.
    /// </summary>
    public string Detail { get; }
}
