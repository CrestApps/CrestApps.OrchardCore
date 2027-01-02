using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>Starts once when a project's actuals reach a share of its budget. Input: ProjectId, Number, Name, Percent.</summary>
public sealed class BudgetThresholdReachedEvent(IStringLocalizer<BudgetThresholdReachedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(BudgetThresholdReachedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Budget Threshold Reached"];
}
