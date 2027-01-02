using CrestApps.Core.Services;
using CrestApps.OrchardCore.Outreach.Models;

namespace CrestApps.OrchardCore.Outreach.Core.Services;

/// <summary>
/// Stores outreach runs.
/// </summary>
public interface IOutreachRunStore : ICatalog<OutreachRun>
{
    /// <summary>
    /// Gets the runs of a record, the newest first.
    /// </summary>
    /// <param name="ownerType">The kind of record.</param>
    /// <param name="ownerId">The id of the record.</param>
    /// <param name="count">The most runs to return.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The runs.</returns>
    Task<IReadOnlyList<OutreachRun>> GetByOwnerAsync(string ownerType, string ownerId, int count, CancellationToken cancellationToken = default);
}
