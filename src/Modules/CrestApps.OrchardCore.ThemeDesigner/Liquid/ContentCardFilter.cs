using CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;
using Fluid;
using Fluid.Values;
using OrchardCore.ContentManagement;
using OrchardCore.Liquid;

namespace CrestApps.OrchardCore.ThemeDesigner.Liquid;

/// <summary>
/// The <c>content_card</c> filter: what a template shows of a content item of any type.
/// <c>{% assign card = Model.ContentItem | content_card %}</c>
/// </summary>
internal sealed class ContentCardFilter : ILiquidFilter
{
    private readonly ContentCardReader _reader;

    public ContentCardFilter(ContentCardReader reader)
    {
        _reader = reader;
    }

    public async ValueTask<FluidValue> ProcessAsync(FluidValue input, FilterArguments arguments, LiquidTemplateContext context)
        => input.ToObjectValue(context) is ContentItem item
            ? FluidValue.Create(await _reader.ReadAsync(item), context.Options)
            : NilValue.Instance;
}
