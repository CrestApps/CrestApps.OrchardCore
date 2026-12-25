using System.ComponentModel.DataAnnotations;
using System.Globalization;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets.Core.Indexes;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;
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
    /// Lists the licenses whose last day falls between two days, both included, in the database.
    /// </summary>
    /// <param name="from">The first day.</param>
    /// <param name="to">The last day.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The licenses.</returns>
    public async Task<IReadOnlyList<SoftwareLicense>> ListExpiringAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var first = AssetDayNumbers.Of(from);
        var last = AssetDayNumbers.Of(to);

        return await LoadedAsync(await Session.Query<SoftwareLicense, SoftwareLicenseIndex>(index => index.ExpiresDay >= first && index.ExpiresDay <= last, collection: CollectionName)
            .ListAsync(cancellationToken));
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

/// <summary>
/// Manages software licenses.
/// </summary>
public sealed class SoftwareLicenseManager : CatalogManager<SoftwareLicense>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareLicenseManager"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="handlers">The handlers.</param>
    /// <param name="logger">The logger.</param>
    public SoftwareLicenseManager(SoftwareLicenseStore store, IEnumerable<ICatalogEntryHandler<SoftwareLicense>> handlers, ILogger<CatalogManager<SoftwareLicense>> logger)
        : base(store, handlers, logger)
    {
    }
}

/// <summary>
/// Checks, numbers and stamps software licenses.
/// </summary>
internal sealed class SoftwareLicenseHandler : CatalogEntryHandlerBase<SoftwareLicense>
{
    private const string Prefix = "SL-";

    private readonly ISession _session;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public SoftwareLicenseHandler(ISession session, IClock clock, IStringLocalizer<SoftwareLicenseHandler> stringLocalizer)
    {
        _session = session;
        _clock = clock;
        S = stringLocalizer;
    }

    public override Task InitializedAsync(InitializedContext<SoftwareLicense> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    public override async Task CreatingAsync(CreatingContext<SoftwareLicense> context, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(context.Model.Number))
        {
            var numbers = await _session.QueryIndex<SoftwareLicenseIndex>(index => index.Number.StartsWith(Prefix), collection: AssetsConstants.CollectionName).ListAsync(cancellationToken);
            var highest = numbers
                .Select(index => int.TryParse(index.Number.AsSpan(Prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0)
                .DefaultIfEmpty(0)
                .Max();

            context.Model.Number = string.Create(CultureInfo.InvariantCulture, $"{Prefix}{highest + 1:00000}");
        }
    }

    public override Task UpdatingAsync(UpdatingContext<SoftwareLicense> context, CancellationToken cancellationToken = default)
    {
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    public override async Task ValidatingAsync(ValidatingContext<SoftwareLicense> context, CancellationToken cancellationToken = default)
    {
        var license = context.Model;

        license.Product = license.Product?.Trim();
        license.AssetIds = [.. (license.AssetIds ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()).Distinct(StringComparer.Ordinal)];

        if (string.IsNullOrWhiteSpace(license.Product))
        {
            context.Result.Fail(new ValidationResult(S["The product is required."], [nameof(SoftwareLicense.Product)]));
        }

        if (license.Seats < 0)
        {
            context.Result.Fail(new ValidationResult(S["The seats can't be fewer than 0."], [nameof(SoftwareLicense.Seats)]));
        }
        else if (license.Seats > 0 && license.AssetIds.Count > license.Seats)
        {
            context.Result.Fail(new ValidationResult(S["The license has {0} seats but is installed on {1} assets.", license.Seats, license.AssetIds.Count], [nameof(SoftwareLicense.AssetIds)]));
        }

        if (license.AssetIds.Count > 0)
        {
            var ids = license.AssetIds.ToArray();
            var found = await _session.QueryIndex<AssetIndex>(index => index.ItemId.IsIn(ids), collection: AssetsConstants.CollectionName).CountAsync(cancellationToken);

            if (found != ids.Length)
            {
                context.Result.Fail(new ValidationResult(S["An asset the license is installed on doesn't exist."], [nameof(SoftwareLicense.AssetIds)]));
            }
        }
    }
}

/// <summary>
/// Keeps an asset a software license is installed on from being deleted.
/// </summary>
public sealed class SoftwareLicenseAssetUsage : IAssetUsage
{
    private readonly SoftwareLicenseStore _licenses;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareLicenseAssetUsage"/> class.
    /// </summary>
    /// <param name="licenses">The license store.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SoftwareLicenseAssetUsage(SoftwareLicenseStore licenses, IStringLocalizer<SoftwareLicenseAssetUsage> stringLocalizer)
    {
        _licenses = licenses;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<string> GetUsageAsync(Asset asset, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(asset);

        var licenses = await _licenses.ListByAssetAsync(asset.ItemId, cancellationToken);

        return licenses.Count == 0 ? null : S["Software licenses are installed on it: {0}.", string.Join(", ", licenses.Select(license => license.Number))];
    }
}
