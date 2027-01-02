using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;
using Fluid;
using Fluid.Values;
using OrchardCore.Liquid;

namespace CrestApps.OrchardCore.ThemeDesigner.Liquid;

/// <summary>
/// The <c>content_cards</c> filter: items of a content type for a section of a page, with the drafts on a page a designer
/// previews. <c>{% assign group = "Event" | content_cards: 6, "Upcoming" %}</c>
/// </summary>
internal sealed class ContentCardsFilter : ILiquidFilter
{
    private readonly ContentCardReader _reader;

    public ContentCardsFilter(ContentCardReader reader)
    {
        _reader = reader;
    }

    public async ValueTask<FluidValue> ProcessAsync(FluidValue input, FilterArguments arguments, LiquidTemplateContext context)
    {
        var count = arguments.Count > 0 ? (int)arguments.At(0).ToNumberValue(context) : ThemeStarterDesignSection.DefaultCount;

        if (!Enum.TryParse<ThemeStarterDesignSectionOrder>(arguments.At(1).ToStringValue(context), ignoreCase: true, out var show))
        {
            show = ThemeStarterDesignSectionOrder.Newest;
        }

        return FluidValue.Create(
            await _reader.ReadGroupAsync(input.ToStringValue(context), Math.Clamp(count, 1, 50), show),
            context.Options);
    }
}
