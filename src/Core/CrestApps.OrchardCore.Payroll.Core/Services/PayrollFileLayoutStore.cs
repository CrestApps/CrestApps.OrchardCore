using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Stores the layouts of the agencies' files in the Payroll collection.
/// </summary>
public sealed class PayrollFileLayoutStore : DocumentCatalog<PayrollFileLayout, PayrollFileLayoutIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PayrollFileLayoutStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public PayrollFileLayoutStore(ISession session)
        : base(session)
    {
        CollectionName = PayrollConstants.CollectionName;
    }
}
