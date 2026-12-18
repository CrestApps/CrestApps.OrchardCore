using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Stores supplier price lists, concurrency-checked, in the <c>Inventory</c> collection.
/// </summary>
public sealed class SupplierPriceListStore : DocumentCatalog<SupplierPriceList, SupplierPriceListIndex>
{
    public SupplierPriceListStore(ISession session)
        : base(session)
    {
        CollectionName = InventoryConstants.CollectionName;
    }

    protected override bool CheckConcurrency => true;

    /// <summary>
    /// Finds a supplier's price list.
    /// </summary>
    /// <param name="supplierAccountId">The supplier's account.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The price list, or <see langword="null"/> when the supplier has none.</returns>
    public async Task<SupplierPriceList> FindBySupplierAsync(string supplierAccountId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(supplierAccountId))
        {
            return null;
        }

        var id = supplierAccountId.Trim();

        return await Session.Query<SupplierPriceList, SupplierPriceListIndex>(index => index.SupplierAccountId == id, collection: CollectionName)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Lists the price lists that price a product.
    /// </summary>
    /// <param name="productId">The product's content item id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The price lists.</returns>
    public async Task<IReadOnlyList<SupplierPriceList>> ListByProductAsync(string productId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(productId))
        {
            return [];
        }

        var lists = await Session.Query<SupplierPriceList, SupplierPriceIndex>(index => index.ProductId == productId, collection: CollectionName)
            .ListAsync(cancellationToken);

        return [.. lists.DistinctBy(list => list.ItemId, StringComparer.Ordinal)];
    }
}

/// <summary>
/// Manages supplier price lists, so their handler checks them the same way for the supplier's editor and a recipe.
/// </summary>
public sealed class SupplierPriceListManager : CatalogManager<SupplierPriceList>
{
    public SupplierPriceListManager(SupplierPriceListStore store, IEnumerable<ICatalogEntryHandler<SupplierPriceList>> handlers, ILogger<CatalogManager<SupplierPriceList>> logger)
        : base(store, handlers, logger)
    {
    }
}

/// <summary>
/// Stamps and checks supplier price lists: a supplier, a currency and at most <see cref="MaxPrices"/> prices, each for a
/// product (found by its SKU when only that is given) at a cost of zero or more, from a quantity of one or more, with a
/// last day not before its first and a lead time from 0 to 365 days; two prices for the same product or variant can't
/// start at the same quantity for the same days.
/// </summary>
internal sealed class SupplierPriceListHandler : CatalogEntryHandlerBase<SupplierPriceList>
{
    /// <summary>
    /// The most prices a list holds.
    /// </summary>
    public const int MaxPrices = 2000;

    /// <summary>
    /// The longest lead time, in days.
    /// </summary>
    public const int MaxLeadTimeDays = 365;

    private readonly IStockItemStore _items;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public SupplierPriceListHandler(IStockItemStore items, IClock clock, IStringLocalizer<SupplierPriceListHandler> stringLocalizer)
    {
        _items = items;
        _clock = clock;
        S = stringLocalizer;
    }

    public override Task InitializedAsync(InitializedContext<SupplierPriceList> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    public override Task InitializingAsync(InitializingContext<SupplierPriceList> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    public override Task CreatingAsync(CreatingContext<SupplierPriceList> context, CancellationToken cancellationToken = default)
    {
        if (context.Model.CreatedUtc == default)
        {
            context.Model.CreatedUtc = _clock.UtcNow;
        }

        return Task.CompletedTask;
    }

    public override async Task UpdatingAsync(UpdatingContext<SupplierPriceList> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        context.Model.ModifiedUtc = _clock.UtcNow;

        // A recipe's update is checked on a copy, then applied to the stored list: its prices named by SKU are given
        // their product here as well.
        foreach (var price in context.Model.Prices ?? [])
        {
            if (price is not null)
            {
                await ResolveAsync(price, cancellationToken);
            }
        }
    }

    public override async Task ValidatingAsync(ValidatingContext<SupplierPriceList> context, CancellationToken cancellationToken = default)
    {
        var list = context.Model;

        list.SupplierAccountId = string.IsNullOrWhiteSpace(list.SupplierAccountId) ? null : list.SupplierAccountId.Trim();
        list.Currency = string.IsNullOrWhiteSpace(list.Currency) ? null : list.Currency.Trim().ToUpperInvariant();
        list.Prices = [.. (list.Prices ?? []).Where(price => price is not null)];

        if (list.SupplierAccountId is null)
        {
            context.Result.Fail(new ValidationResult(S["Choose the supplier the prices are from."], [nameof(SupplierPriceList.SupplierAccountId)]));
        }

        if (list.Currency is not { Length: 3 } || !list.Currency.All(char.IsAsciiLetterUpper))
        {
            context.Result.Fail(new ValidationResult(S["Set the supplier's currency, such as USD, before adding prices."], [nameof(SupplierPriceList.Currency)]));
        }

        if (list.Prices.Count > MaxPrices)
        {
            context.Result.Fail(new ValidationResult(S["A price list holds at most {0} prices.", MaxPrices], [nameof(SupplierPriceList.Prices)]));

            return;
        }

        foreach (var price in list.Prices)
        {
            await CheckAsync(context, price, cancellationToken);
        }

        var repeated = list.Prices
            .Where(price => !string.IsNullOrEmpty(price.ProductId))
            .GroupBy(price => (price.ProductId, price.VariantId, price.MinQuantity, price.ValidFrom, price.ValidTo))
            .FirstOrDefault(group => group.Count() > 1);

        if (repeated is not null)
        {
            context.Result.Fail(new ValidationResult(S["{0} has two prices from {1} units for the same days. Keep one.", Name(repeated.First()), repeated.Key.MinQuantity], [nameof(SupplierPriceList.Prices)]));
        }
    }

    private async Task CheckAsync(ValidatingContext<SupplierPriceList> context, SupplierPrice price, CancellationToken cancellationToken)
    {
        await ResolveAsync(price, cancellationToken);

        if (price.ProductId is null)
        {
            context.Result.Fail(new ValidationResult(price.Sku is null
                ? S["Choose the product of each price."]
                : S["No product counted in stock has the SKU {0}.", price.Sku], [nameof(SupplierPriceList.Prices)]));

            return;
        }

        if (price.MinQuantity < 1)
        {
            context.Result.Fail(new ValidationResult(S["The price of {0} starts at one unit or more.", Name(price)], [nameof(SupplierPriceList.Prices)]));
        }

        if (price.UnitCost < 0m)
        {
            context.Result.Fail(new ValidationResult(S["A cost can't be negative."], [nameof(SupplierPriceList.Prices)]));
        }

        if (price.ValidFrom is { } from && price.ValidTo is { } to && to < from)
        {
            context.Result.Fail(new ValidationResult(S["The price of {0} ends before it starts.", Name(price)], [nameof(SupplierPriceList.Prices)]));
        }

        if (price.LeadTimeDays is < 0 or > MaxLeadTimeDays)
        {
            context.Result.Fail(new ValidationResult(S["The lead time is from 0 to {0} days.", MaxLeadTimeDays], [nameof(SupplierPriceList.Prices)]));
        }
    }

    // Trims a price's ids and gives a price named by SKU alone its product and variant, from the stock item counted for
    // it; the SKU and title are copied from the stock item for display.
    private async Task ResolveAsync(SupplierPrice price, CancellationToken cancellationToken)
    {
        price.ProductId = string.IsNullOrWhiteSpace(price.ProductId) ? null : price.ProductId.Trim();
        price.VariantId = string.IsNullOrWhiteSpace(price.VariantId) ? null : price.VariantId.Trim();
        price.Sku = string.IsNullOrWhiteSpace(price.Sku) ? null : price.Sku.Trim();

        // A recipe can name the product by its SKU alone; the stock item counted for it gives the product and variant.
        var item = price.ProductId is not null
            ? await _items.FindAsync(price.ProductId, price.VariantId, cancellationToken: cancellationToken)
            : price.Sku is not null ? await _items.FindBySkuAsync(price.Sku, cancellationToken: cancellationToken) : null;

        if (price.ProductId is null && item is not null)
        {
            price.ProductId = item.ContentItemId;
            price.VariantId = item.VariantId;
        }

        if (item is not null)
        {
            price.Sku ??= item.Sku;
            price.Title ??= item.Title;
        }
    }

    private static string Name(SupplierPrice price)
        => price.Title ?? price.Sku ?? price.ProductId;
}
