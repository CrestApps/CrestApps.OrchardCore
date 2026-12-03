using CrestApps.OrchardCore.ContentAccessControl.Services;
using Fluid;
using Fluid.Values;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Liquid;
using OrchardCore.Lists.Indexes;
using YesSql;

namespace CrestApps.OrchardCore.ContentAccessControl.Lists;

/// <summary>
/// The query of Orchard Core's <c>list_items</c> and <c>list_count</c> Liquid filters (the published items of a list, in
/// list order), kept to the items the reader may open.
/// </summary>
internal static class ContentAccessListQuery
{
    /// <summary>
    /// Creates the query of the published items of the list a Liquid filter was given, a content item or its id.
    /// </summary>
    /// <param name="input">The filter's input.</param>
    /// <param name="context">The template context.</param>
    /// <param name="session">The session.</param>
    /// <param name="filter">The content access filter.</param>
    /// <returns>The query.</returns>
    public static async Task<IQuery<ContentItem>> CreateAsync(FluidValue input, LiquidTemplateContext context, ISession session, IContentAccessQueryFilter filter)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(context);

        var listContentItemId = input.Type == FluidValues.Object && input.ToObjectValue(context) is ContentItem contentItem
            ? contentItem.ContentItemId
            : input.ToStringValue(context);

        IQuery<ContentItem> query = session.Query<ContentItem>()
            .With<ContainedPartIndex>(index => index.ListContentItemId == listContentItemId)
            .OrderBy(index => index.Order)
            .ThenBy(index => index.Id);

        query.With<ContentItemIndex>(index => index.Published);

        if (await filter.GetReadablePredicateAsync(filter.GetReader()) is { } readable)
        {
            query.With<ContentItemIndex>(readable);
        }

        return query;
    }
}
