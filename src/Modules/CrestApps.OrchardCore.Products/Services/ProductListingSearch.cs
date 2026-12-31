using System.Security.Claims;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Products.Core.Listing;

namespace CrestApps.OrchardCore.Products.Services;

/// <summary>
/// Runs the search of a listing page for its visitor. The products the visitor may not open are left out by the search
/// itself, so every page is full and the total, the pager and the filter counts are those of the products shown.
/// </summary>
public sealed class ProductListingSearch
{
    private readonly IProductSearchService _searchService;
    private readonly IEnumerable<IContentListRestriction> _restrictions;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProductListingSearch"/> class.
    /// </summary>
    /// <param name="searchService">The product search.</param>
    /// <param name="restrictions">The features that restrict single content items.</param>
    public ProductListingSearch(
        IProductSearchService searchService,
        IEnumerable<IContentListRestriction> restrictions)
    {
        _searchService = searchService;
        _restrictions = restrictions;
    }

    /// <summary>
    /// Runs the query, without the products the visitor may not open. When a restriction can't say which they are, it
    /// throws and nothing is searched.
    /// </summary>
    /// <param name="query">The query of the page. Its <see cref="ProductSearchQuery.Skip"/> then says which page was read.</param>
    /// <param name="visitor">The visitor.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The products of the page.</returns>
    public async Task<ProductSearchResult> SearchAsync(ProductSearchQuery query, ClaimsPrincipal visitor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        query.ExcludedContentItemIds = await _restrictions.GetHiddenIdsAsync([.. query.ContentTypes ?? []], visitor, cancellationToken);

        var result = await _searchService.SearchAsync(query, cancellationToken);

        // A page past the last one, such as a link a member shared, shows the last page. The two answers can be cached at
        // different times, so the last page is worked out again when it is gone too.
        while (result.Total > 0 && query.Skip >= result.Total)
        {
            query.Skip = (result.Total - 1) / query.Take * query.Take;
            result = await _searchService.SearchAsync(query, cancellationToken);
        }

        return result;
    }
}
