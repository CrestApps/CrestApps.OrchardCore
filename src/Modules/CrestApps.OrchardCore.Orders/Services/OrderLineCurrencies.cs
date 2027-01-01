using System.Data.Common;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Products.Core.Models;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using YesSql;

namespace CrestApps.OrchardCore.Orders.Services;

/// <summary>
/// Reads which currencies the products of an order name, for an order stored without its own.
/// </summary>
public sealed class OrderLineCurrencies
{
    private readonly IContentManager _contentManager;
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrderLineCurrencies"/> class.
    /// </summary>
    /// <param name="contentManager">The content manager, for the products and the versions an order was priced from.</param>
    /// <param name="contentDefinitionManager">The content definition manager, for the currency of products that name none.</param>
    /// <param name="logger">The logger.</param>
    public OrderLineCurrencies(
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager,
        ILogger<OrderLineCurrencies> logger)
    {
        _contentManager = contentManager;
        _contentDefinitionManager = contentDefinitionManager;
        _logger = logger;
    }

    /// <summary>
    /// Returns every currency the order's lines name, and the one they prove the order was priced in.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <returns>The currencies named: by a line's listed price or product, in the version it was priced from, or as the product
    /// is now when that version is gone or was changed since (a changed version still names one once the product is deleted), or
    /// else by the product's type. The proven one is the only one named, by every line's own unchanged version, at its catalog
    /// price; <see langword="null"/> when nothing proves one.</returns>
    public async Task<(IReadOnlyCollection<string> Named, string Proven)> ReadAsync(Order order)
    {
        ArgumentNullException.ThrowIfNull(order);

        var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var isProven = true;

        foreach (var line in order.Lines ?? [])
        {
            var version = await FindAsync(line.ContentItemVersionId, id => _contentManager.GetVersionAsync(id));
            var isUnchanged = version?.ModifiedUtc <= order.CreatedUtc;
            var product = isUnchanged ? version : await FindCurrentAsync(line.ContentItemId) ?? version;

            // A listed price may have been taken off the product since, and still be on the version it was sold in.
            var own = GetListedCurrency(product, line.PriceId) ?? GetListedCurrency(version, line.PriceId) ?? GetProductCurrency(product);

            if ((own ?? await GetTypeCurrencyAsync(product)) is { } currency)
            {
                named.Add(currency.Trim().ToUpperInvariant());
            }

            // A price staff typed names no currency, whatever its product is priced in.
            isProven &= isUnchanged && own is not null && line.QuotedUnitPrice is null;
        }

        return (named, isProven && named.Count == 1 ? named.First() : null);
    }

    private async Task<ContentItem> FindCurrentAsync(string contentItemId)
        => await FindAsync(contentItemId, id => _contentManager.GetAsync(id, VersionOptions.Published)) ??
            await FindAsync(contentItemId, id => _contentManager.GetAsync(id, VersionOptions.Latest));

    // A product that can't be read, such as one a handler of a module fails on, names nothing. It neither holds up the update nor
    // keeps a paid order from getting the currency of its payment.
    private async Task<ContentItem> FindAsync(string id, Func<string, Task<ContentItem>> find)
    {
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        try
        {
            return await find(id);
        }
        catch (Exception exception) when (exception is not (OperationCanceledException or ConcurrencyException or DbException))
        {
            _logger.LogWarning(exception, "The product '{ContentItemId}' of an order without a currency couldn't be read.", id);

            return null;
        }
    }

    private static string GetListedCurrency(ContentItem product, string priceId)
        => !string.IsNullOrEmpty(priceId) && product is not null && product.TryGet<ProductPricePart>(out var pricing) &&
            pricing.Find(priceId)?.Currency is { } currency && !string.IsNullOrWhiteSpace(currency)
                ? currency
                : null;

    private static string GetProductCurrency(ContentItem product)
        => product is not null && product.TryGet<ProductPart>(out var part) && !string.IsNullOrWhiteSpace(part.Currency) ? part.Currency : null;

    private async Task<string> GetTypeCurrencyAsync(ContentItem product)
    {
        if (string.IsNullOrEmpty(product?.ContentType))
        {
            return null;
        }

        var definition = await _contentDefinitionManager.GetTypeDefinitionAsync(product.ContentType);
        var currency = definition?.Parts.FirstOrDefault(part => part.PartDefinition.Name == nameof(ProductPart))?.GetSettings<ProductPartSettings>().DefaultCurrency;

        return string.IsNullOrWhiteSpace(currency) ? null : currency;
    }
}
