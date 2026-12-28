using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.FollowUps;

/// <summary>
/// Keeps the follow-up of a warranty when an asset is saved, whoever saves it: the editor, a recipe, an import,
/// discovery or an AI tool. A save that leaves the last day as it was changes nothing.
/// </summary>
internal sealed class AssetWarrantyFollowUpTrigger : CatalogEntryHandlerBase<Asset>
{
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="AssetWarrantyFollowUpTrigger"/> class.
    /// </summary>
    /// <param name="services">The services; the scheduler is resolved when used, as what it uses may need the asset
    /// manager, which is built from the asset handlers.</param>
    public AssetWarrantyFollowUpTrigger(IServiceProvider services)
    {
        _services = services;
    }

    public override Task CreatedAsync(CreatedContext<Asset> context, CancellationToken cancellationToken = default)
        => AssetExpiryScheduler.EndDateOf(context.Model) is null ? Task.CompletedTask : SyncAsync(context.Model, cancellationToken);

    public override Task UpdatedAsync(UpdatedContext<Asset> context, CancellationToken cancellationToken = default)
        => SyncAsync(context.Model, cancellationToken);

    public override Task DeletedAsync(DeletedContext<Asset> context, CancellationToken cancellationToken = default)
        => _services.GetRequiredService<AssetExpiryScheduler>().CancelDeletedAsync(new RecordRef(AssetsConstants.RecordKind, context.Model.ItemId), cancellationToken);

    private Task<bool> SyncAsync(Asset asset, CancellationToken cancellationToken)
        => _services.GetRequiredService<AssetExpiryScheduler>().SyncAsync(
            AssetsConstants.FollowUpKinds.WarrantyEnding,
            new RecordRef(AssetsConstants.RecordKind, asset.ItemId),
            AssetExpiryScheduler.EndDateOf(asset),
            cancellationToken);
}

/// <summary>
/// Keeps the follow-up of a software license when it is saved, whoever saves it. A save that leaves the last day as it was
/// changes nothing.
/// </summary>
internal sealed class SoftwareLicenseFollowUpTrigger : CatalogEntryHandlerBase<SoftwareLicense>
{
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareLicenseFollowUpTrigger"/> class.
    /// </summary>
    /// <param name="services">The services; the scheduler is resolved when used.</param>
    public SoftwareLicenseFollowUpTrigger(IServiceProvider services)
    {
        _services = services;
    }

    public override Task CreatedAsync(CreatedContext<SoftwareLicense> context, CancellationToken cancellationToken = default)
        => context.Model.ExpiresOn is null ? Task.CompletedTask : SyncAsync(context.Model, cancellationToken);

    public override Task UpdatedAsync(UpdatedContext<SoftwareLicense> context, CancellationToken cancellationToken = default)
        => SyncAsync(context.Model, cancellationToken);

    public override Task DeletedAsync(DeletedContext<SoftwareLicense> context, CancellationToken cancellationToken = default)
        => _services.GetRequiredService<AssetExpiryScheduler>().CancelDeletedAsync(new RecordRef(AssetsConstants.SoftwareLicenseRecordKind, context.Model.ItemId), cancellationToken);

    private Task<bool> SyncAsync(SoftwareLicense license, CancellationToken cancellationToken)
        => _services.GetRequiredService<AssetExpiryScheduler>().SyncAsync(
            AssetsConstants.FollowUpKinds.SoftwareLicenseExpiring,
            new RecordRef(AssetsConstants.SoftwareLicenseRecordKind, license.ItemId),
            license.ExpiresOn,
            cancellationToken);
}
