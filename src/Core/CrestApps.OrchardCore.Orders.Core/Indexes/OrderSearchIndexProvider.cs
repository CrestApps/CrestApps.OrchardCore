using CrestApps.OrchardCore.Orders.Core.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Orders.Core.Indexes;

/// <summary>
/// Maps an order's customer and items to <see cref="OrderSearchIndex"/>.
/// </summary>
public sealed class OrderSearchIndexProvider : IndexProvider<Order>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OrderSearchIndexProvider"/> class.
    /// </summary>
    public OrderSearchIndexProvider()
    {
        CollectionName = OrderConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<Order> context)
    {
        context.For<OrderSearchIndex>()
            .ExclusiveToDocumentType()
            .Map(order => new[] { order.CustomerName }
                .Concat(order.Lines.Select(line => $"{line.Sku} {line.Title} {line.VariantTitle}"))
                .Where(text => !string.IsNullOrWhiteSpace(text))
                .Select(Normalize)
                .Distinct(StringComparer.Ordinal)
                .Select(text => new OrderSearchIndex { OrderId = order.ItemId, Text = text }));
    }

    private static string Normalize(string text)
    {
        var normalized = text.Trim().ToUpperInvariant();

        return normalized.Length > OrderSearchIndex.MaxTextLength ? normalized[..OrderSearchIndex.MaxTextLength] : normalized;
    }
}
