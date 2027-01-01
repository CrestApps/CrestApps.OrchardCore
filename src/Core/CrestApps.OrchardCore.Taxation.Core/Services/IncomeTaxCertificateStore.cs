using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// Stores the withholding certificates in the Income Tax collection.
/// </summary>
public sealed class IncomeTaxCertificateStore : DocumentCatalog<IncomeTaxCertificate, IncomeTaxCertificateIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxCertificateStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public IncomeTaxCertificateStore(ISession session)
        : base(session)
    {
        CollectionName = TaxationConstants.IncomeTaxCollectionName;
    }
}
