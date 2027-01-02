using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows.Activities;

/// <summary>
/// Describes the recipe schema for the <c>JobRunCompletedEvent</c> workflow event.
/// </summary>
public sealed class JobRunCompletedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    /// <inheritdoc />
    public override string Name { get; } = "JobRunCompletedEvent";

    /// <inheritdoc />
    protected override string Category => "Background";

    /// <inheritdoc />
    protected override string DisplayText => "Job Run Completed Event";

    /// <inheritdoc />
    protected override string Description => "Starts or resumes a workflow when a run of a job ends";

    /// <inheritdoc />
    protected override IEnumerable<string> Outcomes => ["Done"];

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("JobName", WorkflowActivitySchemaBuilders.String("The name of the job whose runs trigger the event. Leave it out for every job."));
        yield return ("Status", WorkflowActivitySchemaBuilders.StringEnum("The runs that trigger the event: Succeeded, or Failed for the runs that failed or were canceled. Leave it out for every run.", "Succeeded", "Failed"));
    }
}
