using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Workflows;

internal sealed class ApplyAchReturnsTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(ApplyAchReturnsTask);

    protected override string DisplayText => "Apply ACH Returns";

    protected override string Description => "Applies the bank's returns and notices of change, from the text of a file or from the files that wait where the originators' files are sent. Writes Returned, Corrected, Pending, NeedsReview, Unmatched, AlreadyImported and Problems to the workflow output AchReturns.";

    protected override string Category => "Banking";

    protected override IEnumerable<string> Outcomes => [ApplyAchReturnsTask.DoneOutcome, ApplyAchReturnsTask.NeedsReviewOutcome, ApplyAchReturnsTask.FailedOutcome];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("FileText", WorkflowActivitySchemaBuilders.Expression("The Liquid template that gives the text of the bank's file. Leave it out to read the files that wait where the originators' files are sent."));
        yield return ("ApplyNotices", WorkflowActivitySchemaBuilders.Boolean("Whether notices of change correct the bank accounts at once. Off, they wait for a person."));
    }
}
