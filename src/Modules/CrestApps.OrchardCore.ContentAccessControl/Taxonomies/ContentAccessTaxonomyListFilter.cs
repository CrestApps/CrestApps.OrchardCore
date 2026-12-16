using CrestApps.OrchardCore.ContentAccessControl.Services;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Taxonomies.Core;
using OrchardCore.Taxonomies.Models;
using YesSql;

namespace CrestApps.OrchardCore.ContentAccessControl.Taxonomies;

/// <summary>
/// Keeps the items a taxonomy term page lists to the ones the reader may open, in the query, so each page of the term is
/// a full page and the pager counts only what the reader can see.
/// </summary>
internal sealed class ContentAccessTaxonomyListFilter : IContentsTaxonomyListFilter
{
    private readonly IContentAccessQueryFilter _filter;

    public ContentAccessTaxonomyListFilter(IContentAccessQueryFilter filter)
    {
        _filter = filter;
    }

    public async Task FilterAsync(IQuery<ContentItem> query, TermPart termPart)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (await _filter.GetReadablePredicateAsync(_filter.GetReader()) is { } readable)
        {
            query.With<ContentItemIndex>(readable);
        }
    }
}
