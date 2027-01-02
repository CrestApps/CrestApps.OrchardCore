using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows.Activities;

/// <summary>
/// Describes the recipe schema for the <c>RunJobTask</c> workflow task.
/// </summary>
public sealed class RunJobTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    /// <inheritdoc />
    public override string Name { get; } = "RunJobTask";

    /// <inheritdoc />
    protected override string Category => "Background";

    /// <inheritdoc />
    protected override string DisplayText => "Run Job Task";

    /// <inheritdoc />
    protected override string Description => "Queues a run of a job, which a single server executes in the background, and can wait for it to end";

    /// <inheritdoc />
    protected override IEnumerable<string> Outcomes => ["Succeeded", "Queued", "Failed"];

    /// <inheritdoc />
    protected override IEnumerable<string> RequiredProperties => ["JobName"];

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("JobName", WorkflowActivitySchemaBuilders.String("The name of the job to run. Only the jobs that can be run from the admin can be run from a workflow."));
        yield return ("RunTitle", WorkflowActivitySchemaBuilders.LiquidExpression("What the run is about, shown next to the title of the job."));
        yield return ("Parameters", WorkflowActivitySchemaBuilders.LiquidExpression("The parameters of the run, a JSON object."));
        yield return ("WaitForCompletion", WorkflowActivitySchemaBuilders.Boolean("When true, the workflow waits for the run and ends with Succeeded or Failed. When false, it goes on at once with Queued. Defaults to true."));
    }
}
