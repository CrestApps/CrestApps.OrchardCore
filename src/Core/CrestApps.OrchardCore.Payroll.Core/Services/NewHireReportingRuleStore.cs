using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Stores the days to report a new hire in the Payroll collection.
/// </summary>
public sealed class NewHireReportingRuleStore : DocumentCatalog<NewHireReportingRule, PayrollNewHireReportingRuleIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="NewHireReportingRuleStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public NewHireReportingRuleStore(ISession session)
        : base(session)
    {
        CollectionName = PayrollConstants.CollectionName;
    }
}
