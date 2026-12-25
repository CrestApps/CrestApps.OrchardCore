using CrestApps.OrchardCore.ContentAccessControl.Services;
using GraphQL;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.GraphQL.Queries;
using OrchardCore.ContentManagement.Records;
using YesSql;

namespace CrestApps.OrchardCore.ContentAccessControl.GraphQL;

/// <summary>
/// Keeps GraphQL content item lists (a content type's query) to the items the reader may open, in the query, so
/// <c>first</c> and <c>skip</c> page through what the reader can see. Orchard Core still checks each item it returns.
/// </summary>
internal sealed class ContentAccessGraphQLFilter : GraphQLFilter<ContentItem>
{
    private readonly IContentAccessQueryFilter _filter;

    public ContentAccessGraphQLFilter(IContentAccessQueryFilter filter)
    {
        _filter = filter;
    }

    public override async Task<IQuery<ContentItem>> PreQueryAsync(IQuery<ContentItem> query, IResolveFieldContext context)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (await _filter.GetReadablePredicateAsync(_filter.GetReader()) is { } readable)
        {
            return query.With<ContentItemIndex>(readable);
        }

        return query;
    }
}
