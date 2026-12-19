using System.Globalization;
using System.Text.Json;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Endpoints;
using CrestApps.OrchardCore.Inventory.Services;
using CrestApps.OrchardCore.Products.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using OrchardCore;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Inventory.Suppliers;

/// <summary>
/// The Price list card of an account's Supplier tab (plan M16 (6)): on the editor, the supplier's prices per product or
/// variant with quantity breaks, valid days and lead times, added and removed as rows, for those who may manage
/// inventory; on the account's page, the same prices for those who may view inventory. The list is saved with the
/// account and checked by the same rules as the <c>SupplierPrices</c> recipe step; its currency is the supplier's.
/// </summary>
internal sealed class SupplierPriceListDisplayDriver : ContentPartDisplayDriver<SupplierPart>
{
    private static readonly LocalizationSource _priceListSource = LocalizationSource.Create<SupplierPriceListDisplayDriver>("Price list");

    private readonly SupplierPriceListManager _lists;
    private readonly SupplierPriceListStore _store;
    private readonly IStockItemStore _items;
    private readonly IProductCurrencyProvider _currencies;
    private readonly ISiteService _siteService;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly LinkGenerator _linkGenerator;

    // The rows posted when the list was refused, shown again instead of the stored ones.
    private List<SupplierPriceRow> _posted;

    public SupplierPriceListDisplayDriver(
        SupplierPriceListManager lists,
        SupplierPriceListStore store,
        IStockItemStore items,
        IProductCurrencyProvider currencies,
        ISiteService siteService,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        LinkGenerator linkGenerator)
    {
        _lists = lists;
        _store = store;
        _items = items;
        _currencies = currencies;
        _siteService = siteService;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        _linkGenerator = linkGenerator;
    }

    public override IDisplayResult Display(SupplierPart part, BuildPartDisplayContext context)
        => Initialize<SupplierPriceListViewModel>("SupplierPriceList_DetailAdmin", async model =>
        {
            var list = await _store.FindBySupplierAsync(part.ContentItem.ContentItemId);

            model.Currency = list?.Currency;
            model.Prices = [.. (list?.Prices ?? [])
                .OrderBy(price => price.Title ?? price.Sku, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(price => price.MinQuantity)
                .ThenBy(price => price.ValidFrom ?? DateOnly.MinValue)];
        })
        .RenderWhen(async () => part.IsSupplier && await CanAsync(InventoryPermissions.ViewInventory))
        .Location(OrchardCoreConstants.DisplayType.DetailAdmin, AccountPageTabs.Location(SupplierPartDisplayDriver.Tab, "2"));

    public override IDisplayResult Edit(SupplierPart part, BuildPartEditorContext context)
        => Initialize<SupplierPriceListEditViewModel>("SupplierPriceList_Edit", async model =>
        {
            var list = await _store.FindBySupplierAsync(part.ContentItem.ContentItemId);

            model.Currency = list?.Currency ?? await CurrencyOfAsync(part);
            model.SearchEndpoint = _httpContextAccessor.HttpContext is { } httpContext ? _linkGenerator.GetPathByName(httpContext, StockItemSearchEndpoints.RouteName) : null;

            if (_posted is not null)
            {
                model.Prices = _posted;
            }
            else
            {
                foreach (var price in list?.Prices ?? [])
                {
                    var item = await _items.FindAsync(price.ProductId, price.VariantId);

                    model.Prices.Add(new SupplierPriceRow
                    {
                        StockItemId = item?.ItemId,
                        ProductId = price.ProductId,
                        VariantId = price.VariantId,
                        Title = price.Title ?? price.Sku,
                        MinQuantity = price.MinQuantity,
                        UnitCost = price.UnitCost,
                        ValidFrom = price.ValidFrom?.ToDateTime(TimeOnly.MinValue),
                        ValidTo = price.ValidTo?.ToDateTime(TimeOnly.MinValue),
                        LeadTimeDays = price.LeadTimeDays,
                    });
                }
            }

            foreach (var row in model.Prices)
            {
                if (!string.IsNullOrEmpty(row.StockItemId) && await _items.FindByIdAsync(row.StockItemId) is { } item)
                {
                    model.ItemNames[row.StockItemId] = string.IsNullOrEmpty(item.Sku) ? item.Title : $"{item.Title} · {item.Sku}";
                }
            }
        })
        .RenderWhen(() => CanAsync(InventoryPermissions.ManageInventory))
        .Location(l => l.Zone("Parts", "2")
            .Tab(SupplierPartDisplayDriver.Tab, AccountPageTabs.GetPosition(SupplierPartDisplayDriver.Tab).ToString(CultureInfo.InvariantCulture))
            .Card(_priceListSource, "20"));

    public override async Task<IDisplayResult> UpdateAsync(SupplierPart part, UpdatePartEditorContext context)
    {
        if (!await CanAsync(InventoryPermissions.ManageInventory))
        {
            return Edit(part, context);
        }

        var model = new SupplierPriceListEditViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix, m => m.Prices);

        var accountId = part.ContentItem.ContentItemId;
        var stored = await _store.FindBySupplierAsync(accountId);
        var rows = (model.Prices ?? []).Where(row => row is not null && !row.IsBlank).ToList();

        // An account that never had prices gets no empty list.
        if (stored is null && rows.Count == 0)
        {
            return Edit(part, context);
        }

        var list = stored ?? await _lists.NewAsync();

        list.SupplierAccountId = accountId;
        list.Currency = await CurrencyOfAsync(part);
        list.Prices = [];

        foreach (var row in rows)
        {
            var item = string.IsNullOrWhiteSpace(row.StockItemId) ? null : await _items.FindByIdAsync(row.StockItemId.Trim());

            // A row the picker can't show (a price for every variant of a product, from a recipe) keeps its product.
            var earlier = stored?.Prices.FirstOrDefault(price => price.ProductId == row.ProductId && price.VariantId == (string.IsNullOrEmpty(row.VariantId) ? null : row.VariantId));

            list.Prices.Add(new SupplierPrice
            {
                ProductId = item?.ContentItemId ?? (string.IsNullOrWhiteSpace(row.StockItemId) ? row.ProductId : null),
                VariantId = item is not null ? item.VariantId : string.IsNullOrWhiteSpace(row.StockItemId) ? row.VariantId : null,
                Sku = item?.Sku ?? earlier?.Sku,
                Title = item?.Title ?? earlier?.Title ?? (string.IsNullOrWhiteSpace(row.Title) ? null : row.Title.Trim()),
                MinQuantity = row.MinQuantity ?? 1,
                UnitCost = row.UnitCost ?? 0m,
                ValidFrom = row.ValidFrom is { } from ? DateOnly.FromDateTime(from) : null,
                ValidTo = row.ValidTo is { } to ? DateOnly.FromDateTime(to) : null,
                LeadTimeDays = row.LeadTimeDays,
            });
        }

        var validation = await _lists.ValidateAsync(list);

        if (!validation.Succeeded)
        {
            foreach (var error in validation.Errors)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.Prices), error.ErrorMessage);
            }

            _posted = rows;

            return Edit(part, context);
        }

        if (stored is null)
        {
            await _lists.CreateAsync(list);
        }
        else
        {
            await _lists.UpdateAsync(list);
        }

        return Edit(part, context);
    }

    // The prices are in the supplier's currency, else the one new purchase orders start with.
    private async Task<string> CurrencyOfAsync(SupplierPart part)
        => string.IsNullOrWhiteSpace(part.Currency)
            ? await PurchaseCurrencyDefaults.GetAsync(_siteService, await _currencies.GetCurrenciesAsync())
            : part.Currency.Trim().ToUpperInvariant();

    private async Task<bool> CanAsync(global::OrchardCore.Security.Permissions.Permission permission)
        => _httpContextAccessor.HttpContext?.User is { } user && await _authorizationService.AuthorizeAsync(user, permission);
}

/// <summary>
/// A supplier's prices, as the account's page shows them.
/// </summary>
public class SupplierPriceListViewModel
{
    public string Currency { get; set; }

    public IReadOnlyList<SupplierPrice> Prices { get; set; } = [];
}

/// <summary>
/// A supplier's prices, as its editor edits them.
/// </summary>
public class SupplierPriceListEditViewModel
{
    public List<SupplierPriceRow> Prices { get; set; } = [];

    [BindNever]
    public string Currency { get; set; }

    [BindNever]
    public string SearchEndpoint { get; set; }

    [BindNever]
    public Dictionary<string, string> ItemNames { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the picker's first choice for a row, as the item selector reads it.
    /// </summary>
    public string InitialItemsJson(SupplierPriceRow row)
        => string.IsNullOrEmpty(row?.StockItemId)
            ? "[]"
            : JsonSerializer.Serialize(new[] { new { value = row.StockItemId, text = ItemNames.TryGetValue(row.StockItemId, out var name) ? name : row.StockItemId } });
}

/// <summary>
/// One price of a supplier's price list in its editor.
/// </summary>
public class SupplierPriceRow
{
    /// <summary>
    /// Gets or sets the stock item picked: the product or variant priced.
    /// </summary>
    public string StockItemId { get; set; }

    /// <summary>
    /// Gets or sets the product of a saved price, kept when no stock item shows it.
    /// </summary>
    public string ProductId { get; set; }

    /// <summary>
    /// Gets or sets the variant of a saved price, kept when no stock item shows it.
    /// </summary>
    public string VariantId { get; set; }

    /// <summary>
    /// Gets or sets the title of a saved price, shown when no stock item shows it.
    /// </summary>
    public string Title { get; set; }

    public int? MinQuantity { get; set; }

    public decimal? UnitCost { get; set; }

    public DateTime? ValidFrom { get; set; }

    public DateTime? ValidTo { get; set; }

    public int? LeadTimeDays { get; set; }

    /// <summary>
    /// Gets whether nothing was entered in the row, which is dropped.
    /// </summary>
    [BindNever]
    public bool IsBlank
        => string.IsNullOrWhiteSpace(StockItemId) && string.IsNullOrWhiteSpace(ProductId) && UnitCost is null;
}

/// <summary>
/// One row of the price list editor, saved or the add button's template (key <c>__KEY__</c>).
/// </summary>
/// <param name="Prefix">The name of the list's fields.</param>
/// <param name="Key">The row's key.</param>
/// <param name="Row">The row.</param>
/// <param name="Editor">The editor.</param>
public sealed record SupplierPriceRowEditor(string Prefix, string Key, SupplierPriceRow Row, SupplierPriceListEditViewModel Editor);
