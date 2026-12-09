using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Carts.Core;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.YesSql.Core.Migrations;
using CrestApps.OrchardCore.YesSql.Core.Services;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.Data.Migration;
using OrchardCore.Modules;
using YesSql;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Carts.Wishlists;


public interface IWishlistStore : ICatalog<Wishlist>
{
    Task<Wishlist> FindByUserAsync(string userId, CancellationToken cancellationToken = default);
}

public sealed class WishlistStore : DocumentCatalog<Wishlist, WishlistIndex>, IWishlistStore
{
    public WishlistStore(ISession session)
        : base(session)
    {
        CollectionName = CartConstants.CollectionName;
    }

    public Task<Wishlist> FindByUserAsync(string userId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(userId)
            ? Task.FromResult<Wishlist>(null)
            : Session.Query<Wishlist, WishlistIndex>(index => index.UserId == userId, collection: CollectionName).FirstOrDefaultAsync(cancellationToken);
}

/// <summary>
/// Saves products to a signed-in shopper's wishlist, newest first, and takes them off.
/// </summary>
public sealed class WishlistService
{
    private readonly IWishlistStore _store;
    private readonly IClock _clock;

    public WishlistService(IWishlistStore store, IClock clock)
    {
        _store = store;
        _clock = clock;
    }

    public Task<Wishlist> GetAsync(string userId, CancellationToken cancellationToken = default)
        => _store.FindByUserAsync(userId, cancellationToken);

    /// <summary>
    /// Finds a product that can be saved to a wishlist: a published content item with a product part.
    /// </summary>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentItemId">The product's content item id.</param>
    /// <returns>The product, or <see langword="null"/> when there is no such product for sale.</returns>
    public static async Task<ContentItem> FindProductAsync(IContentManager contentManager, string contentItemId)
    {
        ArgumentNullException.ThrowIfNull(contentManager);

        return !string.IsNullOrEmpty(contentItemId) &&
            await contentManager.GetAsync(contentItemId, VersionOptions.Published) is { } product &&
            product.Has<ProductPart>()
            ? product
            : null;
    }

    /// <summary>
    /// Loads the wishlist's products that are still for sale, by content item id; a product no longer sold is left out.
    /// </summary>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="wishlist">The wishlist, or <see langword="null"/>.</param>
    /// <returns>The published products of the wishlist.</returns>
    public static async Task<IReadOnlyDictionary<string, ContentItem>> LoadProductsAsync(IContentManager contentManager, Wishlist wishlist)
    {
        ArgumentNullException.ThrowIfNull(contentManager);

        var ids = wishlist?.Items.Select(item => item.ContentItemId).ToList() ?? [];

        return ids.Count == 0
            ? new Dictionary<string, ContentItem>(StringComparer.Ordinal)
            : (await contentManager.GetAsync(ids, VersionOptions.Published))
                .Where(item => item.Has<ProductPart>())
                .ToDictionary(item => item.ContentItemId, StringComparer.Ordinal);
    }

    public async Task<bool> ContainsAsync(string userId, string contentItemId, CancellationToken cancellationToken = default)
        => (await GetAsync(userId, cancellationToken))?.Items.Any(item => item.ContentItemId == contentItemId) == true;

    /// <summary>
    /// Saves a product to the wishlist, at the top. A wishlist keeps its newest 100.
    /// </summary>
    public async Task AddAsync(string userId, string contentItemId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(userId);
        ArgumentException.ThrowIfNullOrEmpty(contentItemId);

        var wishlist = await GetAsync(userId, cancellationToken);
        var isNew = wishlist is null;
        var now = _clock.UtcNow;

        wishlist ??= new Wishlist { ItemId = IdGenerator.GenerateId(), UserId = userId };
        wishlist.Items.RemoveAll(item => item.ContentItemId == contentItemId);
        wishlist.Items.Insert(0, new WishlistItem { ContentItemId = contentItemId, AddedUtc = now });

        if (wishlist.Items.Count > Wishlist.MaxItems)
        {
            wishlist.Items.RemoveRange(Wishlist.MaxItems, wishlist.Items.Count - Wishlist.MaxItems);
        }

        wishlist.ModifiedUtc = now;

        if (isNew)
        {
            await _store.CreateAsync(wishlist, cancellationToken);
        }
        else
        {
            await _store.UpdateAsync(wishlist, cancellationToken);
        }
    }

    public async Task RemoveAsync(string userId, string contentItemId, CancellationToken cancellationToken = default)
    {
        if (await GetAsync(userId, cancellationToken) is not { } wishlist || wishlist.Items.RemoveAll(item => item.ContentItemId == contentItemId) == 0)
        {
            return;
        }

        wishlist.ModifiedUtc = _clock.UtcNow;
        await _store.UpdateAsync(wishlist, cancellationToken);
    }
}
