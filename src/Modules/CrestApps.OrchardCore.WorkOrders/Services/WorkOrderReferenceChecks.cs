using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.Assets.Core.Indexes;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.WorkOrders.Integrations;
using CrestApps.OrchardCore.WorkOrders.Models;
using Microsoft.Extensions.Localization;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.WorkOrders.Services;

/// <summary>
/// Refuses a customer, account or contact that doesn't exist, of the kinds the site can pick.
/// </summary>
internal sealed class WorkOrderCustomerReferenceCheck : IWorkOrderReferenceCheck
{
    private readonly WorkOrderCustomers _customers;

    internal readonly IStringLocalizer S;

    public WorkOrderCustomerReferenceCheck(WorkOrderCustomers customers, IStringLocalizer<WorkOrderCustomerReferenceCheck> stringLocalizer)
    {
        _customers = customers;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> CheckAsync(WorkOrder workOrder, CancellationToken cancellationToken = default)
    {
        var errors = new List<string>();

        foreach (var (kind, id, error) in new[]
        {
            (AssetOwnerKind.Customer, workOrder.CustomerId, S["The customer doesn't exist."]),
            (AssetOwnerKind.Account, workOrder.AccountId, S["The account doesn't exist."]),
            (AssetOwnerKind.Contact, workOrder.ContactId, S["The contact doesn't exist."]),
        })
        {
            if (!string.IsNullOrEmpty(id) && _customers.CanPick(kind) && await _customers.NameAsync(kind, id, cancellationToken) is null)
            {
                errors.Add(error);
            }
        }

        return errors;
    }
}

/// <summary>
/// Refuses an asset that doesn't exist.
/// </summary>
internal sealed class WorkOrderAssetReferenceCheck : IWorkOrderReferenceCheck
{
    private readonly ISession _session;

    internal readonly IStringLocalizer S;

    public WorkOrderAssetReferenceCheck(ISession session, IStringLocalizer<WorkOrderAssetReferenceCheck> stringLocalizer)
    {
        _session = session;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> CheckAsync(WorkOrder workOrder, CancellationToken cancellationToken = default)
    {
        var ids = (workOrder.AssetIds ?? []).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray();

        if (ids.Length == 0)
        {
            return [];
        }

        var found = await _session.QueryIndex<AssetIndex>(index => index.ItemId.IsIn(ids), collection: AssetsConstants.CollectionName)
            .Take(ids.Length)
            .ListAsync(cancellationToken);

        return ids.Except(found.Select(asset => asset.ItemId), StringComparer.Ordinal).Any()
            ? [S["An asset doesn't exist."]]
            : [];
    }
}
