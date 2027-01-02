namespace CrestApps.OrchardCore.Projects.Workflows;

internal sealed class BudgetThresholdReachedEventSchema : ProjectsEventSchema
{
    public override string Name => nameof(BudgetThresholdReachedEvent);

    protected override string DisplayText => "Budget Threshold Reached";

    protected override string Description => "Starts once when a project's actuals reach a share of its budget. Input: ProjectId, Number, Name, ManagerUserId and Percent.";
}
