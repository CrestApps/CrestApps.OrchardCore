using CrestApps.OrchardCore.Assets.Core.Indexes;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Core.Services;

/// <summary>
/// Stores software licenses.
/// </summary>
public sealed class SoftwareLicenseStore : DocumentCatalog<SoftwareLicense, SoftwareLicenseIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareLicenseStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public SoftwareLicenseStore(ISession session)
        : base(session)
    {
        CollectionName = AssetsConstants.CollectionName;
    }

    /// <summary>
    /// Lists the licenses installed on an asset, by product, in the database.
    /// </summary>
    /// <param name="assetId">The asset.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The licenses.</returns>
    public async Task<IReadOnlyList<SoftwareLicense>> ListByAssetAsync(string assetId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(assetId))
        {
            return [];
        }

        var licenses = await Session.Query<SoftwareLicense, SoftwareLicenseAssetIndex>(index => index.AssetId == assetId, collection: CollectionName).ListAsync(cancellationToken);

        return [.. (await LoadedAsync(licenses)).OrderBy(license => license.Product, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>
    /// Returns a page of the licenses, searched by product or number and filtered by account, ordered by product.
    /// </summary>
    /// <param name="search">The text, or <see langword="null"/>.</param>
    /// <param name="accountId">The account, or <see langword="null"/> for every one.</param>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">How many to return.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many match, and the page.</returns>
    public async Task<(int Count, IReadOnlyList<SoftwareLicense> Items)> PageAsync(string search, string accountId, int skip, int take, CancellationToken cancellationToken = default)
    {
        var query = Session.Query<SoftwareLicense, SoftwareLicenseIndex>(collection: CollectionName);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim();

            query = query.Where(index => index.Product.Contains(text) || index.Number.Contains(text));
        }

        if (!string.IsNullOrEmpty(accountId))
        {
            query = query.Where(index => index.AccountId == accountId);
        }

        var count = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(index => index.Product).ThenBy(index => index.Number).Skip(skip).Take(take).ListAsync(cancellationToken);

        return (count, await LoadedAsync(items));
    }
}
