using CrestApps.OrchardCore.ContentAccessControl.Services;
using Fluid;
using Fluid.Values;
using OrchardCore.Liquid;
using YesSql;

namespace CrestApps.OrchardCore.ContentAccessControl.Lists;

/// <summary>
/// Replaces Orchard Core's <c>list_count</c> Liquid filter: the number of published items of a list that the reader may
/// open.
/// </summary>
internal sealed class ContentAccessListCountFilter : ILiquidFilter
{
    /// <summary>
    /// The name of Orchard Core's filter.
    /// </summary>
    public const string Name = "list_count";

    private readonly ISession _session;
    private readonly IContentAccessQueryFilter _filter;

    public ContentAccessListCountFilter(ISession session, IContentAccessQueryFilter filter)
    {
        _session = session;
        _filter = filter;
    }

    public async ValueTask<FluidValue> ProcessAsync(FluidValue input, FilterArguments arguments, LiquidTemplateContext ctx)
    {
        var query = await ContentAccessListQuery.CreateAsync(input, ctx, _session, _filter);

        return NumberValue.Create(await query.CountAsync());
    }
}
