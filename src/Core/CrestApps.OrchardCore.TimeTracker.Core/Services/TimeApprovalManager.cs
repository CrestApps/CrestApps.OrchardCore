using CrestApps.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.TimeTracker.Core.Services;

/// <summary>
/// Manages time approvals, so their handlers run (recipes and deployments read and write them through it).
/// </summary>
public sealed class TimeApprovalManager : CatalogManager<TimeApproval>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalManager"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="handlers">The handlers.</param>
    /// <param name="logger">The logger.</param>
    public TimeApprovalManager(TimeApprovalStore store, IEnumerable<ICatalogEntryHandler<TimeApproval>> handlers, ILogger<CatalogManager<TimeApproval>> logger)
        : base(store, handlers, logger)
    {
    }
}
