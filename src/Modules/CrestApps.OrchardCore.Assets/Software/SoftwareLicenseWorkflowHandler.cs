using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Assets.Models;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Software;

/// <summary>
/// Starts the license events after a license is saved or deleted.
/// </summary>
internal sealed class SoftwareLicenseWorkflowHandler : CatalogEntryHandlerBase<SoftwareLicense>
{
    public override Task CreatedAsync(CreatedContext<SoftwareLicense> context, CancellationToken cancellationToken = default)
        => AssetWorkflowEvents.TriggerAsync(AssetsConstants.Events.SoftwareLicenseCreated, context.Model);

    public override Task UpdatedAsync(UpdatedContext<SoftwareLicense> context, CancellationToken cancellationToken = default)
        => AssetWorkflowEvents.TriggerAsync(AssetsConstants.Events.SoftwareLicenseUpdated, context.Model);

    public override Task DeletedAsync(DeletedContext<SoftwareLicense> context, CancellationToken cancellationToken = default)
        => AssetWorkflowEvents.TriggerAsync(AssetsConstants.Events.SoftwareLicenseDeleted, context.Model);
}
