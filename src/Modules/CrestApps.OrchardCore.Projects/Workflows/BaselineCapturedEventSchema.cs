namespace CrestApps.OrchardCore.Projects.Workflows;

internal sealed class BaselineCapturedEventSchema : ProjectsEventSchema
{
    public override string Name => nameof(BaselineCapturedEvent);

    protected override string DisplayText => "Baseline Captured";

    protected override string Description => "Starts when a baseline of a project is captured. Input: ProjectId, Number, Name, BaselineId and BaselineName.";
}
