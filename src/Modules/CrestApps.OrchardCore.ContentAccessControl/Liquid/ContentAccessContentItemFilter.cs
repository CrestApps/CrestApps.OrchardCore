using CrestApps.OrchardCore.ContentAccessControl.Services;
using Fluid;
using Fluid.Values;
using OrchardCore.Liquid;

namespace CrestApps.OrchardCore.ContentAccessControl.Liquid;

/// <summary>
/// Replaces Orchard Core's <c>content_item_id</c> Liquid filter, which templates use to load the items a content picker
/// holds (<c>Model.ContentItem.Content.Article.Related.ContentItemIds | content_item_id</c>) or an item by its id, with no
/// check. A restricted item the reader may not open is left out of a list, in the order given, and a single one comes
/// back empty; other items come back as Orchard Core returns them.
/// </summary>
internal sealed class ContentAccessContentItemFilter : ILiquidFilter
{
    /// <summary>
    /// The name of Orchard Core's filter.
    /// </summary>
    public const string Name = "content_item_id";

    private readonly ContentAccessReadableItems _items;

    public ContentAccessContentItemFilter(ContentAccessReadableItems items)
    {
        _items = items;
    }

    public async ValueTask<FluidValue> ProcessAsync(FluidValue input, FilterArguments arguments, LiquidTemplateContext ctx)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(ctx);

        if (input.Type == FluidValues.Array)
        {
            var ids = new List<string>();

            await foreach (var value in input.EnumerateAsync(ctx))
            {
                ids.Add(value.ToStringValue(ctx));
            }

            return FluidValue.Create(await _items.GetAsync(ids), ctx.Options);
        }

        return await _items.GetAsync(input.ToStringValue(ctx)) is { } contentItem
            ? FluidValue.Create(contentItem, ctx.Options)
            : NilValue.Instance;
    }
}
