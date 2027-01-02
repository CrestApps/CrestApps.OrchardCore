using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Services;
using OrchardCore.DataSources;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Inventory.Reports.DataSources;

/// <summary>
/// Applies the requisition scope to a data set's read.
/// </summary>
internal static class PurchaseRequisitionReportScope
{
    public static async Task<Func<IQueryIndex<PurchaseRequisitionIndex>, IQueryIndex<PurchaseRequisitionIndex>>> RestrictAsync(IPurchaseRequisitionAccessService access, DataSourceContext context)
    {
        if (await access.ApplyScopeAsync(context?.User) is not { } scope)
        {
            return null;
        }

        var predicate = PurchaseRequisitionScopeFilter.ToPredicate(scope);

        return rows => rows.Where(predicate);
    }
}
