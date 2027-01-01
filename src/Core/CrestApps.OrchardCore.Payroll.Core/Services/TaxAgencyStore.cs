using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Stores the agencies payroll taxes are paid to in the Payroll collection.
/// </summary>
public sealed class TaxAgencyStore : DocumentCatalog<TaxAgency, PayrollTaxAgencyIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TaxAgencyStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public TaxAgencyStore(ISession session)
        : base(session)
    {
        CollectionName = PayrollConstants.CollectionName;
    }
}
