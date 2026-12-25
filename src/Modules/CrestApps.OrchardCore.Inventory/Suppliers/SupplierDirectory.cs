using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using OrchardCore.ContentManagement;
using YesSql;

namespace CrestApps.OrchardCore.Inventory.Suppliers;

/// <summary>
/// The suppliers are the published accounts whose supplier part says so, read through the supplier index.
/// </summary>
internal sealed class SupplierDirectory : ISupplierDirectory
{
    // A business buys from tens of suppliers; the list offered on a purchase order is capped all the same.
    private const int MaxSuppliers = 500;

    private readonly ISession _session;
    private readonly IContentManager _contentManager;

    public SupplierDirectory(ISession session, IContentManager contentManager)
    {
        _session = session;
        _contentManager = contentManager;
    }

    public async Task<IReadOnlyList<SupplierInfo>> ListAsync(CancellationToken cancellationToken = default)
    {
        var rows = await _session.QueryIndex<SupplierIndex>()
            .OrderBy(index => index.Name)
            .Take(MaxSuppliers)
            .ListAsync(cancellationToken);
        var ids = rows.Select(row => row.AccountContentItemId).Distinct(StringComparer.Ordinal).ToArray();

        if (ids.Length == 0)
        {
            return [];
        }

        var items = (await _contentManager.GetAsync(ids, VersionOptions.Published)).ToDictionary(item => item.ContentItemId, StringComparer.Ordinal);

        return [.. ids.Where(items.ContainsKey).Select(id => ToInfo(items[id])).Where(info => info is not null)];
    }

    public async Task<SupplierInfo> FindAsync(string accountId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(accountId))
        {
            return null;
        }

        var item = await _contentManager.GetAsync(accountId.Trim(), VersionOptions.Published);

        return item is null ? null : ToInfo(item);
    }

    internal static SupplierInfo ToInfo(ContentItem item)
    {
        if (!item.TryGet<SupplierPart>(out var part) || !part.IsSupplier)
        {
            return null;
        }

        return new SupplierInfo(
            item.ContentItemId,
            item.DisplayText,
            string.IsNullOrWhiteSpace(part.SupplierCode) ? null : part.SupplierCode.Trim(),
            string.IsNullOrWhiteSpace(part.OrderEmail) ? null : part.OrderEmail.Trim(),
            part.LeadTimeDays,
            string.IsNullOrWhiteSpace(part.Currency) ? null : part.Currency.Trim().ToUpperInvariant());
    }
}
