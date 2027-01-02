using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using Microsoft.Extensions.Logging;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Core.Services;

/// <summary>
/// Manages software licenses.
/// </summary>
public sealed class SoftwareLicenseManager : CatalogManager<SoftwareLicense>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareLicenseManager"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="handlers">The handlers.</param>
    /// <param name="logger">The logger.</param>
    public SoftwareLicenseManager(SoftwareLicenseStore store, IEnumerable<ICatalogEntryHandler<SoftwareLicense>> handlers, ILogger<CatalogManager<SoftwareLicense>> logger)
        : base(store, handlers, logger)
    {
    }
}
