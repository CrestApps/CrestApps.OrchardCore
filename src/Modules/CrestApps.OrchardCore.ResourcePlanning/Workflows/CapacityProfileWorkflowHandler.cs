using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.ResourcePlanning.Models;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

/// <summary>
/// Starts <see cref="CapacityProfileChangedEvent"/> after a capacity profile is saved or removed, whoever saved it.
/// </summary>
internal sealed class CapacityProfileWorkflowHandler : CatalogEntryHandlerBase<CapacityProfile>
{
    public override Task CreatedAsync(CreatedContext<CapacityProfile> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Created");

    public override Task UpdatedAsync(UpdatedContext<CapacityProfile> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Updated");

    public override Task DeletedAsync(DeletedContext<CapacityProfile> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Deleted");

    private static Task Trigger(CapacityProfile profile, string change)
    {
        ResourcePlanningWorkflowTrigger.Trigger(nameof(CapacityProfileChangedEvent), new Dictionary<string, object>
        {
            ["CapacityProfileId"] = profile.ItemId,
            ["StaffMemberId"] = profile.StaffMemberId,
            ["Source"] = profile.Source.ToString(),
            ["Change"] = change,
        }, profile.ItemId);

        return Task.CompletedTask;
    }
}
