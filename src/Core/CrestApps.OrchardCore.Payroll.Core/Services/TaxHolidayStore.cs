using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Stores the legal holidays that move a tax deposit in the Payroll collection.
/// </summary>
public sealed class TaxHolidayStore : DocumentCatalog<TaxHoliday, PayrollTaxHolidayIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TaxHolidayStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public TaxHolidayStore(ISession session)
        : base(session)
    {
        CollectionName = PayrollConstants.CollectionName;
    }
}
