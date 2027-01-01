using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Stores the limits of garnishment orders in the Payroll collection.
/// </summary>
public sealed class GarnishmentLimitStore : DocumentCatalog<GarnishmentLimit, PayrollGarnishmentLimitIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="GarnishmentLimitStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public GarnishmentLimitStore(ISession session)
        : base(session)
    {
        CollectionName = PayrollConstants.CollectionName;
    }
}
