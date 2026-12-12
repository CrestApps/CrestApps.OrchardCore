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

        if (serials.Length == 0 || string.IsNullOrEmpty(context.Issue.AccountId))
        {
            return;
        }

        if (string.IsNullOrEmpty(context.Item.AssetTypeId))
        {
            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("The serialized units of the stock item '{StockItemId}' were delivered without becoming assets: its product names no asset type.", context.Item.ItemId);
            }

            return;
        }

        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

        foreach (var unit in serials)
        {
            var asset = await _assets.FindByExternalKeyAsync(InventoryConstants.AssetKeySource, unit.ItemId, cancellationToken);

            if (asset is null)
            {
                asset = await _manager.NewAsync(cancellationToken: cancellationToken);
                asset.Name = context.Item.Title ?? unit.Title;
                asset.AssetTypeId = context.Item.AssetTypeId;
                asset.ProductId = context.Item.ContentItemId;
                asset.SerialNumber = unit.Number;
                asset.OwnerKind = AssetOwnerKind.Account;
                asset.OwnerId = context.Issue.AccountId;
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

            unit.AssetId = asset.ItemId;
            await LinkAsync(asset, context, cancellationToken);
        }
    }

    // The asset is linked to what it was bought through, once.
    private async Task LinkAsync(Asset asset, StockIssueContext context, CancellationToken cancellationToken)
    {
        if (context.Issue.IssuedFor.Kind != InventoryConstants.RecordKinds.PurchaseRequisition)
        {
            return;
        }

        var from = new RecordRef(AssetsConstants.RecordKind, asset.ItemId);

        if (await _links.FindAsync(from, context.Issue.IssuedFor, InventoryConstants.LinkKinds.ProcuredBy, cancellationToken) is not null)
        {
            return;
        }

        await _links.AddAsync(new RecordLink
        {
            ItemId = UniqueId.GenerateId(),
            From = from,
            To = context.Issue.IssuedFor,
            Kind = InventoryConstants.LinkKinds.ProcuredBy,
            CreatedById = context.Actor?.Id,
            CreatedUtc = _clock.UtcNow,
        }, cancellationToken);
    }
}
