using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Stores the pay a state counts differently in the Payroll collection.
/// </summary>
public sealed class PayCodeStateRuleStore : DocumentCatalog<PayCodeStateRule, PayrollPayCodeStateRuleIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PayCodeStateRuleStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public PayCodeStateRuleStore(ISession session)
        : base(session)
    {
        CollectionName = PayrollConstants.CollectionName;
    }
}
