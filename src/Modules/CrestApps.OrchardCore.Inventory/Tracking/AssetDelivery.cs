using CrestApps.Core;
using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// Makes each serialized unit delivered to a customer into the customer's asset (plan M16): of the product's asset
/// type, with its serial number, deployed and in use from the day it was delivered, keyed by the unit so delivering
/// again never makes a second asset, and linked to the purchase requisition it was bought through.
/// </summary>
internal sealed class AssetDeliveryObserver : IStockIssueObserver
{
    // A serial number this many assets of one owner share is a placeholder, as in asset discovery.
    private const int MaxSerialNumberMatches = 50;

    private readonly AssetStore _assets;
    private readonly AssetManager _manager;
    private readonly IRecordLinkStore _links;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    public AssetDeliveryObserver(
        AssetStore assets,
        AssetManager manager,
        IRecordLinkStore links,
        ILocalClock localClock,
        IClock clock,
        ILogger<AssetDeliveryObserver> logger)
    {
        _assets = assets;
        _manager = manager;
        _links = links;
        _localClock = localClock;
        _clock = clock;
        _logger = logger;
    }

    public async Task IssuedAsync(StockIssueContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var serials = context.Units.Where(unit => unit.Kind == StockTracking.Serial).ToArray();
        var (ownerKind, ownerId) = OwnerOf(context.Issue);

        if (serials.Length == 0 || ownerId is null)
        {
            return;
        }

        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

        foreach (var unit in serials)
        {
            // The unit's own asset; else the one asset of its new owner, or of no customer, that already has its serial
            // number, such as one a monitoring agent reported or one entered by hand, which takes the unit's key so it never
            // becomes a second asset.
            var asset = await _assets.FindByExternalKeyAsync(InventoryConstants.AssetKeySource, unit.ItemId, cancellationToken)
                ?? await AdoptBySerialNumberAsync(unit, context.Item.ContentItemId, ownerKind, ownerId, cancellationToken);

            if (asset is null)
            {
                if (string.IsNullOrEmpty(context.Item.AssetTypeId))
                {
                    if (_logger.IsEnabled(LogLevel.Information))
                    {
                        _logger.LogInformation("The serialized unit '{UnitId}' of the stock item '{StockItemId}' was delivered without becoming an asset: its product names no asset type.", unit.ItemId, context.Item.ItemId);
                    }

                    continue;
                }

                asset = await _manager.NewAsync(cancellationToken: cancellationToken);
                asset.Name = context.Item.Title ?? unit.Title;
                asset.AssetTypeId = context.Item.AssetTypeId;
                asset.ProductId = context.Item.ContentItemId;
                asset.SerialNumber = unit.Number;
                asset.OwnerKind = ownerKind;
                asset.OwnerId = ownerId;
                asset.Status = AssetStatus.Active;
                asset.LifecycleState = AssetLifecycleState.Deployed;
                asset.InstallDate = today;
                asset.ExternalKeys = [new AssetExternalKey { Source = InventoryConstants.AssetKeySource, Key = unit.ItemId }];

                var validation = await _manager.ValidateAsync(asset, cancellationToken);

                if (!validation.Succeeded)
                {
                    if (_logger.IsEnabled(LogLevel.Warning))
                    {
                        _logger.LogWarning("The serial number '{UnitId}' was delivered without becoming an asset: {Errors}", unit.ItemId, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));
                    }

                    continue;
                }

                await _manager.CreateAsync(asset, cancellationToken);
            }
            else if (await UpdateOwnerAsync(asset, ownerKind, ownerId, today, cancellationToken) is { Count: > 0 } errors)
            {
                if (_logger.IsEnabled(LogLevel.Warning))
                {
                    _logger.LogWarning("The asset '{AssetId}' of the serial number '{UnitId}' wasn't moved to its new customer: {Errors}", asset.ItemId, unit.ItemId, string.Join(" ", errors));
                }
            }

            unit.AssetId = asset.ItemId;
            await LinkAsync(asset, context, cancellationToken);
        }
    }

    // An account when the units go to one, else the buyer who signs in.
    private static (AssetOwnerKind Kind, string Id) OwnerOf(StockIssue issue)
        => !string.IsNullOrEmpty(issue.AccountId)
            ? (AssetOwnerKind.Account, issue.AccountId)
            : !string.IsNullOrEmpty(issue.UserId) ? (AssetOwnerKind.Customer, issue.UserId) : (AssetOwnerKind.Account, null);

    // Serial numbers are only unique within a maker's own, so another customer's asset with the same one is another device: only
    // an asset of the unit's new owner, or of no customer, is a match, as in asset discovery. A unit has no maker to compare;
    // an asset of another product is another device all the same.
    private async Task<Asset> AdoptBySerialNumberAsync(TrackedUnit unit, string productId, AssetOwnerKind ownerKind, string ownerId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(unit.Number))
        {
            return null;
        }

        var owned = await _assets.ListBySerialNumberAsync(unit.Number, ownerKind, ownerId, MaxSerialNumberMatches, cancellationToken);

        if (owned.Count == MaxSerialNumberMatches)
        {
            return null;
        }

        var candidates = owned.Where(asset => string.IsNullOrEmpty(asset.ProductId) || string.Equals(asset.ProductId, productId, StringComparison.Ordinal)).ToArray();

        // With several (a serial number typed twice), or one that is another unit's, the unit makes an asset of its own.
        if (candidates.Length != 1 || candidates[0].ExternalKeys?.Any(key => string.Equals(key.Source, InventoryConstants.AssetKeySource, StringComparison.Ordinal)) == true)
        {
            return null;
        }

        var asset = candidates[0];

        asset.ExternalKeys ??= [];
        asset.ExternalKeys.Add(new AssetExternalKey { Source = InventoryConstants.AssetKeySource, Key = unit.ItemId });

        return asset;
    }

    // A unit delivered again, such as after it came back, belongs to its new customer, unless the owner is kept by hand.
    private async Task<IReadOnlyList<string>> UpdateOwnerAsync(Asset asset, AssetOwnerKind ownerKind, string ownerId, DateOnly today, CancellationToken cancellationToken)
    {
        if (!AssetFields.IsManual(asset, AssetFields.Owner) && (asset.OwnerKind != ownerKind || asset.OwnerId != ownerId))
        {
            asset.OwnerKind = ownerKind;
            asset.OwnerId = ownerId;
            asset.Status = AssetStatus.Active;
            asset.LifecycleState = AssetLifecycleState.Deployed;
            asset.InstallDate = today;
        }

        var validation = await _manager.ValidateAsync(asset, cancellationToken);

        if (!validation.Succeeded)
        {
            return [.. validation.Errors.Select(error => error.ErrorMessage)];
        }

        await _manager.UpdateAsync(asset, cancellationToken: cancellationToken);

        return [];
    }

    // The asset is linked to what it was bought through, or delivered for, once.
    private async Task LinkAsync(Asset asset, StockIssueContext context, CancellationToken cancellationToken)
    {
        if (context.Issue.IssuedFor.IsEmpty)
        {
            return;
        }

        var from = new RecordRef(AssetsConstants.RecordKind, asset.ItemId);
        var kind = context.Issue.IssuedFor.Kind == InventoryConstants.RecordKinds.PurchaseRequisition
            ? InventoryConstants.LinkKinds.ProcuredBy
            : InventoryConstants.LinkKinds.DeliveredBy;

        if (await _links.FindAsync(from, context.Issue.IssuedFor, kind, cancellationToken) is not null)
        {
            return;
        }

        await _links.AddAsync(new RecordLink
        {
            ItemId = UniqueId.GenerateId(),
            From = from,
            To = context.Issue.IssuedFor,
            Kind = kind,
            CreatedById = context.Actor?.Id,
            CreatedUtc = _clock.UtcNow,
        }, cancellationToken);
    }
}
