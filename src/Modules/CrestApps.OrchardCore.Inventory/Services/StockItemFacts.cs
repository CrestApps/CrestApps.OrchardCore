using System.Security.Claims;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Products.Core.Listing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;

namespace CrestApps.OrchardCore.Inventory.Services;

/// <summary>
/// What is known about some stock items beside their counts: the units on their way from suppliers, and the fields the
/// store keeps on the products, such as who supplies them and in what packs.
/// </summary>
internal sealed class StockItemFacts
{
    private readonly ILookup<string, IncomingStock> _incoming;
    private readonly Dictionary<string, IReadOnlyDictionary<string, object>> _productFields;

    private StockItemFacts(ILookup<string, IncomingStock> incoming, Dictionary<string, IReadOnlyDictionary<string, object>> productFields)
    {
        _incoming = incoming;
        _productFields = productFields;
    }

    /// <summary>
    /// Reads the facts of a page of stock items.
    /// </summary>
    /// <param name="services">The services of the request.</param>
    /// <param name="caller">Who asks: the fields of a product they may not view are left out.</param>
    /// <param name="items">The stock items.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The facts.</returns>
    public static async Task<StockItemFacts> LoadAsync(IServiceProvider services, ClaimsPrincipal caller, IReadOnlyCollection<StockItem> items, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(items);

        // Without the purchase orders feature nothing is known to be on its way, which is not the same as nothing coming.
        var incoming = services.GetService<IPurchaseOrderStore>() is { } orders
            ? (await orders.ListIncomingAsync(items.Select(item => item.ItemId), cancellationToken)).ToLookup(entry => entry.StockItemId, StringComparer.Ordinal)
            : null;
        var fields = new Dictionary<string, IReadOnlyDictionary<string, object>>(StringComparer.Ordinal);

        if (services.GetService<ProductFieldReader>() is { } reader && services.GetService<IContentManager>() is { } contentManager)
        {
            var authorizationService = services.GetRequiredService<IAuthorizationService>();
            var ids = items.Select(item => item.ContentItemId).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray();

            foreach (var product in ids.Length == 0 ? [] : await contentManager.GetAsync(ids))
            {
                if (caller is null || !await authorizationService.AuthorizeAsync(caller, CommonPermissions.ViewContent, product))
                {
                    continue;
                }

                var values = new Dictionary<string, object>(StringComparer.Ordinal);

                foreach (var field in await reader.ReadAsync(product))
                {
                    // Two fields of different parts may carry the same label; the first one keeps it.
                    values.TryAdd(field.Label, field.Value);
                }

                if (values.Count > 0)
                {
                    fields[product.ContentItemId] = values;
                }
            }
        }

        return new StockItemFacts(incoming, fields);
    }

    /// <summary>
    /// Gets what is on its way for a stock item, the delivery expected first at the top.
    /// </summary>
    /// <param name="item">The stock item.</param>
    /// <returns>The deliveries, or <see langword="null"/> when the store keeps no purchase orders.</returns>
    public IEnumerable<IncomingStock> Incoming(StockItem item)
        => _incoming?[item.ItemId];

    /// <summary>
    /// Gets the fields of a stock item's product, by the name people read.
    /// </summary>
    /// <param name="item">The stock item.</param>
    /// <returns>The values, or <see langword="null"/> when there is none to show.</returns>
    public IReadOnlyDictionary<string, object> ProductFields(StockItem item)
        => item.ContentItemId is null ? null : _productFields.GetValueOrDefault(item.ContentItemId);
}
