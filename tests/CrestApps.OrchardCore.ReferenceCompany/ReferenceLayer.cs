namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// One layer of the reference company: the features it needs, how its tables are written into a site, and how its records
/// are read back.
/// </summary>
public abstract class ReferenceLayer
{
    /// <summary>
    /// Gets the name of the layer, one of <see cref="ReferenceLayers"/>.
    /// </summary>
    public abstract string Name { get; }

    /// <summary>
    /// Gets the layers that are set up before this one.
    /// </summary>
    public virtual IReadOnlyList<string> Requires => [ReferenceLayers.Core];

    /// <summary>
    /// Gets the features of the site the layer needs.
    /// </summary>
    public abstract IReadOnlyList<string> Features { get; }

    /// <summary>
    /// Writes the layer's records into a site.
    /// </summary>
    /// <param name="context">The site and the tables.</param>
    /// <returns>A task.</returns>
    public abstract Task SeedAsync(ReferenceSeedContext context);

    /// <summary>
    /// Reads the layer's records from a site.
    /// </summary>
    /// <param name="services">The tenant's services.</param>
    /// <param name="state">What the records are added to.</param>
    /// <returns>A task.</returns>
    public abstract Task ReadStateAsync(IServiceProvider services, CompanyState state);
}
