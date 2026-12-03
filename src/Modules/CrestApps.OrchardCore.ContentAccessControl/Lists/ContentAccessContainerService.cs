using System.Globalization;
using System.Linq.Expressions;
using CrestApps.OrchardCore.ContentAccessControl.Services;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Lists.Indexes;
using OrchardCore.Lists.Models;
using OrchardCore.Lists.Services;
using OrchardCore.Navigation;
using YesSql;

namespace CrestApps.OrchardCore.ContentAccessControl.Lists;

/// <summary>
/// Wraps Orchard Core's list container service so a list part keeps its published items to what the reader may open,
/// in the query itself: each page is a full page, the next and previous links and the item count stay right. Lists of
/// other statuses (the admin's latest, draft and own items) and readers who see everything go to the wrapped service
/// unchanged.
/// </summary>
/// <remarks>
/// The queries are those of Orchard Core's <c>ContainerService</c> (4.0), with the content access predicate added on
/// <see cref="ContentItemIndex"/>.
/// </remarks>
internal sealed class ContentAccessContainerService : IContainerService
{
    private readonly IContainerService _inner;
    private readonly ISession _session;
    private readonly IContentManager _contentManager;
    private readonly IContentAccessQueryFilter _filter;

    public ContentAccessContainerService(IContainerService inner, ISession session, IContentManager contentManager, IContentAccessQueryFilter filter)
    {
        _inner = inner;
        _session = session;
        _contentManager = contentManager;
        _filter = filter;
    }

    public Task<int> GetNextOrderNumberAsync(string contentItemId)
        => _inner.GetNextOrderNumberAsync(contentItemId);

    public Task UpdateContentItemOrdersAsync(IEnumerable<ContentItem> contentItems, int orderOfFirstItem)
        => _inner.UpdateContentItemOrdersAsync(contentItems, orderOfFirstItem);

    public Task SetInitialOrder(string contentType)
        => _inner.SetInitialOrder(contentType);

    public async Task<int> GetItemCountAsync(string listContentItemId, ContainedItemOptions options)
    {
        var readable = await GetReadableAsync(options);

        if (readable is null)
        {
            return await _inner.GetItemCountAsync(listContentItemId, options);
        }

        IQuery<ContentItem> query = _session.Query<ContentItem>().With<ContainedPartIndex>(index => index.ListContentItemId == listContentItemId);

        Filter(query, options, readable);

        return await query.CountAsync();
    }

    public async Task<IEnumerable<ContentItem>> QueryContainedItemsAsync(string contentItemId, bool enableOrdering, Pager pager, ContainedItemOptions containedItemOptions)
    {
        ArgumentNullException.ThrowIfNull(pager);

        var readable = await GetReadableAsync(containedItemOptions);

        if (readable is null)
        {
            return await _inner.QueryContainedItemsAsync(contentItemId, enableOrdering, pager, containedItemOptions);
        }

        IQuery<ContentItem> query = _session.Query<ContentItem>().With<ContainedPartIndex>(index => index.ListContentItemId == contentItemId);

        Filter(query, containedItemOptions, readable);

        if (enableOrdering)
        {
            query.With<ContainedPartIndex>().OrderBy(index => index.Order);
        }
        else
        {
            query.With<ContentItemIndex>().OrderByDescending(index => index.CreatedUtc);
        }

        query.Skip(pager.GetStartIndex()).Take(pager.PageSize);

        return await query.ListAsync(_contentManager);
    }

    public async Task<IEnumerable<ContentItem>> QueryContainedItemsAsync(string contentItemId, bool enableOrdering, PagerSlim pager, ContainedItemOptions containedItemOptions)
    {
        ArgumentNullException.ThrowIfNull(pager);

        var readable = await GetReadableAsync(containedItemOptions);

        if (readable is null)
        {
            return await _inner.QueryContainedItemsAsync(contentItemId, enableOrdering, pager, containedItemOptions);
        }

        var before = pager.Before;
        var after = pager.After;

        // Before the first item shown, newest first going back; after the last one, going on; or the first page.
        var query = before is not null
            ? Window(contentItemId, enableOrdering, before, cursorIsBefore: true)
            : Window(contentItemId, enableOrdering, after, cursorIsBefore: false);

        Filter(query, containedItemOptions, readable);
        query.Take(pager.PageSize + 1);

        var items = (await query.ListAsync(_contentManager)).ToList();

        if (items.Count == 0)
        {
            return items;
        }

        var full = items.Count == pager.PageSize + 1;

        if (before is not null)
        {
            items.Reverse();
            pager.Before = null;
            pager.After = Cursor(items[^1], enableOrdering);

            if (full)
            {
                items.RemoveAt(0);
                pager.Before = Cursor(items[0], enableOrdering);
            }

            return items;
        }

        pager.Before = after is not null ? Cursor(items[0], enableOrdering) : null;
        pager.After = null;

        if (full)
        {
            items.RemoveAt(items.Count - 1);
            pager.After = Cursor(items[^1], enableOrdering);
        }

        return items;
    }

    // Only a list of published items is filtered: the other statuses are the admin's, whose items are authorized
    // one by one where they are opened.
    private async Task<Expression<Func<ContentItemIndex, bool>>> GetReadableAsync(ContainedItemOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.Status != ContentsStatus.Published)
        {
            return null;
        }

        return await _filter.GetReadablePredicateAsync(_filter.GetReader());
    }

    // The items of the list from a cursor: by their order in the list or by when they were created, the way Orchard's
    // container service pages a list.
    private IQuery<ContentItem> Window(string contentItemId, bool enableOrdering, string cursor, bool cursorIsBefore)
    {
        if (enableOrdering)
        {
            var contained = _session.Query<ContentItem>().With(OrderedFilter(contentItemId, cursor, cursorIsBefore));

            return cursorIsBefore
                ? contained.OrderByDescending(index => index.Order)
                : contained.OrderBy(index => index.Order);
        }

        IQuery<ContentItem> query = _session.Query<ContentItem>().With<ContainedPartIndex>(index => index.ListContentItemId == contentItemId);
        var byDate = query.With<ContentItemIndex>();

        if (cursor is not null)
        {
            DateTime? created = new DateTime(long.Parse(cursor, CultureInfo.InvariantCulture));

            if (cursorIsBefore)
            {
                byDate.Where(index => index.CreatedUtc > created);
            }
            else
            {
                byDate.Where(index => index.CreatedUtc < created);
            }
        }

        if (cursorIsBefore)
        {
            byDate.OrderBy(index => index.CreatedUtc);
        }
        else
        {
            byDate.OrderByDescending(index => index.CreatedUtc);
        }

        return query;
    }

    private static Expression<Func<ContainedPartIndex, bool>> OrderedFilter(string contentItemId, string cursor, bool cursorIsBefore)
    {
        if (cursor is null)
        {
            return index => index.ListContentItemId == contentItemId;
        }

        var order = int.Parse(cursor, CultureInfo.InvariantCulture);

        return cursorIsBefore
            ? index => index.Order < order && index.ListContentItemId == contentItemId
            : index => index.Order > order && index.ListContentItemId == contentItemId;
    }

    private static void Filter(IQuery<ContentItem> query, ContainedItemOptions options, Expression<Func<ContentItemIndex, bool>> readable)
    {
        if (!string.IsNullOrEmpty(options.DisplayText))
        {
            query.With<ContentItemIndex>(index => index.DisplayText.Contains(options.DisplayText));
        }

        query.With<ContentItemIndex>(index => index.Published);
        query.With<ContentItemIndex>(readable);
    }

    private static string Cursor(ContentItem item, bool enableOrdering)
    {
        if (enableOrdering)
        {
            return item.TryGet<ContainedPart>(out var containedPart) ? containedPart.Order.ToString(CultureInfo.InvariantCulture) : null;
        }

        return item.CreatedUtc?.Ticks.ToString(CultureInfo.InvariantCulture);
    }
}
