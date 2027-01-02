using CrestApps.OrchardCore.Payroll.LocalTaxes.Indexes;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Services;

/// <summary>
/// Stores how each state's local tax codes are found in the Payroll collection.
/// </summary>
public sealed class LocalTaxCodeRuleStore : DocumentCatalog<LocalTaxCodeRule, PayrollLocalTaxCodeRuleIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="LocalTaxCodeRuleStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public LocalTaxCodeRuleStore(ISession session)
        : base(session)
    {
        CollectionName = PayrollConstants.CollectionName;
    }
}
