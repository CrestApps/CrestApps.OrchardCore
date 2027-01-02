using System.Security.Claims;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Http;
using OrchardCore.Localization;
using YesSql;
using ISession = YesSql.ISession;
using YesSql.Services;

namespace CrestApps.OrchardCore.Inventory.Procurement;

/// <summary>
/// Turns the hardware section of an accepted estimate into a purchase requisition (plan M10, M16): each chosen item
/// line counted in stock (found by its product, else its SKU) becomes a requisition line from the item's preferred
/// supplier (else the supplier with the lowest valid price), at the supplier's valid price, else the line's unit cost. The requisition is submitted, names the estimate as its demand and the estimate's
/// account as the customer. Invoicing runs it once per estimate and section.
/// </summary>
internal sealed class RequisitionEstimateConversionTarget : IEstimateConversionTarget
{
    private readonly PurchaseRequisitionManager _requisitions;
    private readonly IStockItemStore _items;
    private readonly ISupplierDirectory _suppliers;
    private readonly ISupplierPriceService _prices;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public RequisitionEstimateConversionTarget(
        PurchaseRequisitionManager requisitions,
        IStockItemStore items,
        IHttpContextAccessor httpContextAccessor,
        ISupplierDirectory suppliers = null,
        ISupplierPriceService prices = null)
    {
        _requisitions = requisitions;
        _items = items;
        _httpContextAccessor = httpContextAccessor;
        _suppliers = suppliers;
        _prices = prices;
    }

    public string Name => InventoryConstants.RecordKinds.PurchaseRequisition;

    public bool CanConvert(Estimate estimate, EstimateSection section)
        => estimate is not null && section is not null && HardwareLines(section).Count > 0;

    public async Task<string> ConvertAsync(Estimate estimate, EstimateSection section, CancellationToken cancellationToken = default)
    {
        if (!CanConvert(estimate, section))
        {
            return null;
        }

        var requisition = await _requisitions.NewAsync(cancellationToken: cancellationToken);
        var user = _httpContextAccessor.HttpContext?.User;

        requisition.Title = string.IsNullOrWhiteSpace(section.Title) ? estimate.Number ?? estimate.ItemId : $"{estimate.Number} {section.Title}".Trim();
        requisition.Demand = new RecordRef(InvoicingConstants.EstimateReferenceType, estimate.ItemId);
        requisition.AccountId = estimate.BillTo?.Party is { Kind: PartyKinds.Account } party && !party.IsEmpty ? party.Id : null;
        requisition.Currency = estimate.Currency;
        requisition.OwnerId = user?.FindFirstValue(ClaimTypes.NameIdentifier);
        requisition.Author = user?.Identity?.Name;
        requisition.Note = estimate.Reference;

        foreach (var line in HardwareLines(section))
        {
            var item = await FindItemAsync(line, cancellationToken);

            if (item is null)
            {
                continue;
            }

            var supplier = string.IsNullOrEmpty(item.PreferredSupplierAccountId) || _suppliers is null ? null : await _suppliers.FindAsync(item.PreferredSupplierAccountId, cancellationToken);

            var requisitionLine = new PurchaseRequisitionLine
            {
                StockItemId = item.ItemId,
                Title = item.Title ?? line.Name,
                Sku = item.Sku ?? line.Sku,
                Quantity = (int)Math.Ceiling(line.Quantity),
                UnitCost = line.EstimateOptions?.UnitCost ?? 0m,
                SupplierAccountId = supplier?.AccountId,
                Supplier = supplier?.Name,
                SourceLineId = line.Id,
            };

            // The supplier's valid price replaces the quote's estimated cost; without a usual supplier, the supplier
            // with the lowest valid price is picked.
            if (_prices is not null)
            {
                await _prices.PriceRequisitionLineAsync(requisition, requisitionLine, item, cancellationToken);
            }

            requisition.Lines.Add(requisitionLine);
        }

        // Nothing on the section is counted in stock: there is nothing to buy.
        if (requisition.Lines.Count == 0)
        {
            return null;
        }

        requisition.Status = PurchaseRequisitionStatus.Submitted;
        requisition.SubmittedUtc = requisition.CreatedUtc;

        var validation = await _requisitions.ValidateAsync(requisition, cancellationToken);

        if (!validation.Succeeded)
        {
            return null;
        }

        await _requisitions.CreateAsync(requisition, cancellationToken);

        return $"{InventoryConstants.RecordKinds.PurchaseRequisition}:{requisition.ItemId}";
    }

    internal static IReadOnlyList<DocumentLine> HardwareLines(EstimateSection section)
        => [.. section.IncludedLines.Where(line => line.Kind == DocumentLineKind.Item && line.Quantity > 0 && (!string.IsNullOrWhiteSpace(line.ProductId) || !string.IsNullOrWhiteSpace(line.Sku)))];

    private async Task<StockItem> FindItemAsync(DocumentLine line, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(line.Sku) && await _items.FindBySkuAsync(line.Sku.Trim(), cancellationToken: cancellationToken) is { Archived: false } bySku)
        {
            return bySku;
        }

        return string.IsNullOrWhiteSpace(line.ProductId)
            ? null
            : await _items.FindAsync(line.ProductId.Trim(), null, cancellationToken: cancellationToken) is { Archived: false } byProduct ? byProduct : null;
    }
}

/// <summary>
/// Moves requisitions on when units ordered for them arrive.
/// </summary>
internal sealed class RequisitionReceiptHandler : IPurchaseOrderReceiptHandler
{
    private readonly IPurchaseRequisitionService _requisitions;

    public RequisitionReceiptHandler(IPurchaseRequisitionService requisitions)
    {
        _requisitions = requisitions;
    }

    public Task ReceivingAsync(PurchaseOrderReceiptContext context, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task ReceivedAsync(PurchaseOrderReceiptContext context, CancellationToken cancellationToken = default)
        => _requisitions.ReceivedAsync(context.Order, context.Lines, cancellationToken);
}

/// <summary>
/// Releases the requisition lines of a purchase order that is canceled or deleted, so they can be ordered again.
/// </summary>
internal sealed class RequisitionPurchaseOrderHandler : IPurchaseOrderHandler
{
    private readonly IPurchaseRequisitionService _requisitions;

    public RequisitionPurchaseOrderHandler(IPurchaseRequisitionService requisitions)
    {
        _requisitions = requisitions;
    }

    public Task OrderingAsync(PurchaseOrderOrderingContext context, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task ClosedAsync(PurchaseOrder order, CancellationToken cancellationToken = default)
        => _requisitions.ReleaseAsync(order, cancellationToken);
}

/// <summary>
/// Purchase requisitions as records other records link to and pickers find, as the requisition scope lets a user see
/// them.
/// </summary>
internal sealed class PurchaseRequisitionRecordSource : IRecordSource
{
    private const int MaxResults = 50;

    private static readonly LocalizationSource _displayName = LocalizationSource.Create<PurchaseRequisitionRecordSource>("Purchase requisition");

    private readonly ISession _session;
    private readonly IPurchaseRequisitionAccessService _access;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public PurchaseRequisitionRecordSource(ISession session, IPurchaseRequisitionAccessService access, IHttpContextAccessor httpContextAccessor)
    {
        _session = session;
        _access = access;
        _httpContextAccessor = httpContextAccessor;
    }

    public string Kind => InventoryConstants.RecordKinds.PurchaseRequisition;

    [JsonIgnore]
    public LocalizationSource DisplayName => _displayName;

    public async Task<bool> CanSearchAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => await _access.ApplyScopeAsync(user, cancellationToken) is not null;

    public async Task<IReadOnlyList<RecordSummary>> SearchAsync(RecordSearch search, CancellationToken cancellationToken = default)
    {
        if (await _access.ApplyScopeAsync(search?.User ?? _httpContextAccessor.HttpContext?.User, cancellationToken) is not { } scope)
        {
            return [];
        }

        var query = _session.Query<PurchaseRequisition, PurchaseRequisitionIndex>(PurchaseRequisitionScopeFilter.ToPredicate(scope), collection: InventoryConstants.CollectionName);
        var text = search?.Text?.Trim().ToUpperInvariant();

        if (!string.IsNullOrEmpty(text))
        {
            query = query.Where(index => index.Number.StartsWith(text) || index.NormalizedTitle.Contains(text));
        }

        var take = Math.Clamp(search?.Count ?? MaxResults, 1, MaxResults);

        return [.. (await query.OrderByDescending(index => index.CreatedUtc).Take(take).ListAsync(cancellationToken)).Select(Summary)];
    }

    public async Task<IReadOnlyDictionary<string, RecordSummary>> GetSummariesAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
    {
        var wanted = (ids ?? []).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray();

        if (wanted.Length == 0 || await _access.ApplyScopeAsync(_httpContextAccessor.HttpContext?.User, cancellationToken) is not { } scope)
        {
            return new Dictionary<string, RecordSummary>(StringComparer.Ordinal);
        }

        var requisitions = await _session.Query<PurchaseRequisition, PurchaseRequisitionIndex>(PurchaseRequisitionScopeFilter.ToPredicate(scope), collection: InventoryConstants.CollectionName)
            .Where(index => index.ItemId.IsIn(wanted))
            .ListAsync(cancellationToken);

        return requisitions.ToDictionary(requisition => requisition.ItemId, Summary, StringComparer.Ordinal);
    }

    private RecordSummary Summary(PurchaseRequisition requisition)
        => new()
        {
            Id = requisition.ItemId,
            Title = $"{requisition.Number} {requisition.Title}".Trim(),
            Description = requisition.Status.ToString(),
            AdminUrl = $"~/Admin/requisitions/{requisition.ItemId}",
        };
}
