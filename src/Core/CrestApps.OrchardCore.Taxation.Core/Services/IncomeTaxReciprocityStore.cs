using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// Stores the agreements between states in the Income Tax collection.
/// </summary>
public sealed class IncomeTaxReciprocityStore : DocumentCatalog<IncomeTaxReciprocity, IncomeTaxReciprocityIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxReciprocityStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public IncomeTaxReciprocityStore(ISession session)
        : base(session)
    {
        CollectionName = TaxationConstants.IncomeTaxCollectionName;
    }
}
