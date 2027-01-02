using CrestApps.OrchardCore.ThemeDesigner.Services;
using Fluid;
using Fluid.Values;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Liquid;
using OrchardCore.Lists.Indexes;
using OrchardCore.Lists.Liquid;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.ThemeDesigner.Liquid;

/// <summary>
/// The <c>list_items</c> filter of Orchard Core, with the drafts of the items on a page a designer previews.
/// </summary>
internal sealed class ThemeListItemsFilter : ILiquidFilter
{
    private readonly ListItemsFilter _inner;
    private readonly ISession _session;
    private readonly ThemeWaitingListItems _waitingItems;

    public ThemeListItemsFilter(
        ListItemsFilter inner,
        ISession session,
        ThemeWaitingListItems waitingItems)
    {
        _inner = inner;
        _session = session;
        _waitingItems = waitingItems;
    }

    public async ValueTask<FluidValue> ProcessAsync(FluidValue input, FilterArguments arguments, LiquidTemplateContext context)
        => await _waitingItems.AreShownAsync()
            ? FluidValue.Create(await QueryAsync(_session, _waitingItems, input, context), context.Options)
            : await _inner.ProcessAsync(input, arguments, context);

    internal static async Task<IReadOnlyList<ContentItem>> QueryAsync(ISession session, ThemeWaitingListItems waitingItems, FluidValue input, LiquidTemplateContext context)
    {
        var listContentItemId = input.Type == FluidValues.Object && input.ToObjectValue(context) is ContentItem list
            ? list.ContentItemId
            : input.ToStringValue(context);

        return await waitingItems.FilterAsync(await session.Query<ContentItem>()
            .With<ContainedPartIndex>(index => index.ListContentItemId == listContentItemId)
            .OrderBy(index => index.Order)
            .ThenBy(index => index.Id)
            .With<ContentItemIndex>(index => index.Latest)
            .ListAsync());
    }
}
