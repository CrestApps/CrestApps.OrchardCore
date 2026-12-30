using OrchardCore.ContentManagement;
using OrchardCore.Lists.Models;
using OrchardCore.Lists.Services;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// The items of a list as Orchard Core reads them, with the drafts of the items on a page a designer previews.
/// </summary>
internal sealed class ThemeContainerService : IContainerService
{
    private readonly IContainerService _inner;
    private readonly ThemeWaitingListItems _waitingItems;

    public ThemeContainerService(
        IContainerService inner,
        ThemeWaitingListItems waitingItems)
    {
        _inner = inner;
        _waitingItems = waitingItems;
    }

    public async Task<int> GetItemCountAsync(string listContentItemId, ContainedItemOptions options)
        => await _inner.GetItemCountAsync(listContentItemId, await WithDraftsAsync(options) ?? options);

    public async Task<IEnumerable<ContentItem>> QueryContainedItemsAsync(string contentItemId, bool enableOrdering, Pager pager, ContainedItemOptions containedItemOptions)
        => await WithDraftsAsync(containedItemOptions) is { } withDrafts
            ? await _waitingItems.FilterAsync(await _inner.QueryContainedItemsAsync(contentItemId, enableOrdering, pager, withDrafts))
            : await _inner.QueryContainedItemsAsync(contentItemId, enableOrdering, pager, containedItemOptions);

    public async Task<IEnumerable<ContentItem>> QueryContainedItemsAsync(string contentItemId, bool enableOrdering, PagerSlim pager, ContainedItemOptions containedItemOptions)
        => await WithDraftsAsync(containedItemOptions) is { } withDrafts
            ? await _waitingItems.FilterAsync(await _inner.QueryContainedItemsAsync(contentItemId, enableOrdering, pager, withDrafts))
            : await _inner.QueryContainedItemsAsync(contentItemId, enableOrdering, pager, containedItemOptions);

    public Task UpdateContentItemOrdersAsync(IEnumerable<ContentItem> contentItems, int orderOfFirstItem)
        => _inner.UpdateContentItemOrdersAsync(contentItems, orderOfFirstItem);

    public Task<int> GetNextOrderNumberAsync(string contentItemId)
        => _inner.GetNextOrderNumberAsync(contentItemId);

    public Task SetInitialOrder(string containerContentType)
        => _inner.SetInitialOrder(containerContentType);

    // The caller keeps its options, and only a list that asks for published items gets more than it asked for.
    private async Task<ContainedItemOptions> WithDraftsAsync(ContainedItemOptions options)
        => options is { Status: ContentsStatus.Published } && await _waitingItems.AreShownAsync()
            ? new ContainedItemOptions { DisplayText = options.DisplayText, Status = ContentsStatus.Latest }
            : null;
}
