using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>Starts once when a milestone is achieved. Input: ProjectId, TaskId, Number, Title, AchievedUtc, BillingTrigger.</summary>
public sealed class MilestoneAchievedEvent(IStringLocalizer<MilestoneAchievedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(MilestoneAchievedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Milestone Achieved"];
}
