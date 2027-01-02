using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Api;

/// <summary>
/// A change order as the <c>project.change_order.approved</c> webhook gives it: what changed, never the amount.
/// </summary>
public sealed class ChangeOrderApiModel
{
    public string Id { get; init; }

    public string ProjectId { get; init; }

    public string Number { get; init; }

    public string Title { get; init; }

    public string PhaseId { get; init; }

    public string Category { get; init; }

    public int EffortDeltaMinutes { get; init; }

    public string Status { get; init; }

    public DateTime? DecidedUtc { get; init; }

    public string DecidedBy { get; init; }

    public DateTime? AppliedUtc { get; init; }

    /// <summary>
    /// Builds the model of a change order, without its amount.
    /// </summary>
    /// <param name="changeOrder">The change order.</param>
    /// <returns>The model.</returns>
    public static ChangeOrderApiModel From(ChangeOrder changeOrder)
    {
        ArgumentNullException.ThrowIfNull(changeOrder);

        return new ChangeOrderApiModel
        {
            Id = changeOrder.ItemId,
            ProjectId = changeOrder.ProjectId,
            Number = changeOrder.Number,
            Title = changeOrder.Title,
            PhaseId = changeOrder.PhaseId,
            Category = changeOrder.Category.ToString(),
            EffortDeltaMinutes = changeOrder.EffortDeltaMinutes,
            Status = changeOrder.Status.ToString(),
            DecidedUtc = changeOrder.DecidedUtc,
            DecidedBy = changeOrder.DecidedBy,
            AppliedUtc = changeOrder.AppliedUtc,
        };
    }
}
