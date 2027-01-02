using System.Xml;
using System.Xml.Schema;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// Keeps the agencies' schema files in the site's settings and checks files against them.
/// </summary>
public interface IAgencyXmlSchemaService
{
    /// <summary>
    /// Gets the schema files of a kind.
    /// </summary>
    /// <param name="kind">The kind (<see cref="AgencyXmlSchemaKinds"/>).</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The files; none when the site wasn't given any.</returns>
    Task<IReadOnlyList<AgencyXmlSchemaFile>> GetAsync(string kind, CancellationToken cancellationToken = default);

    /// <summary>
    /// Keeps the schema files of a kind in place of the ones before.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="files">The files, or none to remove them.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What is wrong with them, in which case nothing is kept.</returns>
    Task<IReadOnlyList<string>> SetAsync(string kind, IReadOnlyList<AgencyXmlSchemaFile> files, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks a file against the schema of its kind.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="xml">The file.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What doesn't follow the schema, or <see langword="null"/> when the site has no schema to check with.</returns>
    Task<IReadOnlyList<string>> CheckAsync(string kind, string xml, CancellationToken cancellationToken = default);
}
