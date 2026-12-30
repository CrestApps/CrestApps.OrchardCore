using CrestApps.OrchardCore.ThemeDesigner.Services;
using Fluid;
using Fluid.Values;
using OrchardCore.Liquid;
using OrchardCore.Lists.Liquid;
using YesSql;

namespace CrestApps.OrchardCore.ThemeDesigner.Liquid;

/// <summary>
/// The <c>list_count</c> filter of Orchard Core, which counts what <see cref="ThemeListItemsFilter"/> lists.
/// </summary>
internal sealed class ThemeListCountFilter : ILiquidFilter
{
    private readonly ListCountFilter _inner;
    private readonly ISession _session;
    private readonly ThemeWaitingListItems _waitingItems;

    public ThemeListCountFilter(
        ListCountFilter inner,
        ISession session,
        ThemeWaitingListItems waitingItems)
    {
        _inner = inner;
        _session = session;
        _waitingItems = waitingItems;
    }

    public async ValueTask<FluidValue> ProcessAsync(FluidValue input, FilterArguments arguments, LiquidTemplateContext context)
        => await _waitingItems.AreShownAsync()
            ? NumberValue.Create((await ThemeListItemsFilter.QueryAsync(_session, _waitingItems, input, context)).Count)
            : await _inner.ProcessAsync(input, arguments, context);
}
