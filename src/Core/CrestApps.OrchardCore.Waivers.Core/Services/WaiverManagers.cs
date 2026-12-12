using CrestApps.Core.Handlers;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Waivers.Models;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Waivers.Core.Services;

/// <summary>
/// Manages waiver documents.
/// </summary>
public sealed class WaiverDocumentManager : CatalogManager<WaiverDocument>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WaiverDocumentManager"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="handlers">The handlers.</param>
    /// <param name="logger">The logger.</param>
    public WaiverDocumentManager(WaiverDocumentStore store, IEnumerable<ICatalogEntryHandler<WaiverDocument>> handlers, ILogger<CatalogManager<WaiverDocument>> logger)
        : base(store, handlers, logger)
    {
    }
}

/// <summary>
/// Manages waiver signatures for recipes and deployments. Signing and withdrawing go through
/// <see cref="Waivers.Services.IWaiverSignatureService"/>.
/// </summary>
public sealed class WaiverSignatureManager : CatalogManager<WaiverSignature>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WaiverSignatureManager"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="handlers">The handlers.</param>
    /// <param name="logger">The logger.</param>
    public WaiverSignatureManager(WaiverSignatureStore store, IEnumerable<ICatalogEntryHandler<WaiverSignature>> handlers, ILogger<CatalogManager<WaiverSignature>> logger)
        : base(store, handlers, logger)
    {
    }
}
