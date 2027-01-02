using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.FollowUps.Workflows;

internal abstract class FollowUpActivitySchemaBase : WorkflowActivitySchemaDefinitionBase
{
    protected const string Liquid = " A plain string that supports Liquid.";

    protected override string Category => "Follow-ups";

    protected static IEnumerable<(string Name, JsonSchemaBuilder Schema)> Target()
    {
        yield return ("FollowUpKind", WorkflowActivitySchemaBuilders.String("The technical name of the kind of follow-up, such as ProposalFollowUp." + Liquid));
        yield return ("SubjectKind", WorkflowActivitySchemaBuilders.String("The kind of the record the follow-up is about, such as Estimate." + Liquid));
        yield return ("SubjectId", WorkflowActivitySchemaBuilders.String("The id of the record the follow-up is about." + Liquid));
    }
}

internal sealed class FollowUpDueEventSchema : FollowUpActivitySchemaBase
{
    public override string Name => nameof(FollowUpDueEvent);

    protected override string DisplayText => "Follow-up Due Event";

    protected override string Description => "Starts when a step of a follow-up is due and inside its send window, once per step. Input: FollowUpId, Kind, Subject, SubjectKind, SubjectId, RecipientKind, RecipientId, Step, StepCount, IsLastStep, DueUtc, AnchorUtc and the follow-up's data.";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [("FollowUpKind", WorkflowActivitySchemaBuilders.String("Only follow-ups of this kind, by its technical name; empty for every kind."))];
}

internal sealed class ScheduleFollowUpTaskSchema : FollowUpActivitySchemaBase
{
    public override string Name => nameof(ScheduleFollowUpTask);

    protected override string DisplayText => "Schedule Follow-up Task";

    protected override string Description => "Starts a follow-up of a kind about a record, on the kind's schedule or the one given. Scheduling again replaces the open follow-up of the same kind about the record. Writes the follow-up id to the workflow output FollowUpId. Skipped when the kind is turned off or has no steps.";

    protected override IEnumerable<string> Outcomes => ["Done", "Skipped", "Failed"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        foreach (var property in Target())
        {
            yield return property;
        }

        yield return ("RecipientKind", WorkflowActivitySchemaBuilders.String("The kind of party the follow-up is for, such as User or Contact; empty for nobody in particular." + Liquid));
        yield return ("RecipientId", WorkflowActivitySchemaBuilders.String("The id of the party the follow-up is for." + Liquid));
        yield return ("StartUtc", WorkflowActivitySchemaBuilders.String("When the schedule starts, an ISO 8601 UTC time; now when empty." + Liquid));
        yield return ("Schedule", WorkflowActivitySchemaBuilders.String("Days after the start, or before the date for a kind that counts back to one, such as 2, 5, 10 (h for hours), to use instead of the kind's schedule; the kind's when empty." + Liquid));
    }
}

internal sealed class CancelFollowUpTaskSchema : FollowUpActivitySchemaBase
{
    public override string Name => nameof(CancelFollowUpTask);

    protected override string DisplayText => "Cancel Follow-up Task";

    protected override string Description => "Cancels the open follow-ups of a kind about a record, so their remaining steps are never sent. Writes how many were canceled to the workflow output CanceledFollowUps.";

    protected override IEnumerable<string> Outcomes => ["Done", "NotFound"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        foreach (var property in Target())
        {
            yield return property;
        }

        yield return ("Reason", WorkflowActivitySchemaBuilders.String("Why the follow-up is canceled, shown on its timeline." + Liquid));
    }
}
