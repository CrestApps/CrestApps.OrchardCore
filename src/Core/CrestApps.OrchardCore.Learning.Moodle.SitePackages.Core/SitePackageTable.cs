namespace CrestApps.OrchardCore.Learning.Moodle.SitePackages;

/// <summary>
/// A table of a package.
/// </summary>
public sealed class SitePackageTable
{
    /// <summary>
    /// Gets or sets how many rows were written.
    /// </summary>
    public long Rows { get; set; }

    /// <summary>
    /// Gets or sets how many rows the database counted in a query of its own.
    /// </summary>
    public long Counted { get; set; }

    /// <summary>
    /// Gets or sets the columns the exporter looked for and did not find.
    /// </summary>
    public IList<string> MissingColumns { get; set; } = [];

    /// <summary>
    /// Gets or sets the columns of the table the exporter does not know, which are not in the package.
    /// </summary>
    public IList<string> UnknownColumns { get; set; } = [];
}
