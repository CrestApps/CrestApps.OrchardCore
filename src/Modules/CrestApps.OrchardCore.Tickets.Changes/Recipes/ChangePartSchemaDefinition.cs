using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using CrestApps.OrchardCore.Tickets.Models;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Tickets.Changes.Recipes;

/// <summary>
/// Describes <see cref="ChangePart"/> to CrestApps Recipes.
/// </summary>
internal sealed class ChangePartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(ChangePart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "Makes a ticket a change: its type, risk, plans, planned window and approval. The site moves its state, score and approval as the change is worked.",
            (nameof(ChangePart.Type), Choice<ChangeType>("Standard (pre-approved, from a template), Normal (approved by its CAB first) or Emergency (implemented at once, approved after).")),
            (nameof(ChangePart.State), Choice<ChangeState>("Where the change is in its life.")),
            (nameof(ChangePart.Risk), Choice<ChangeRisk>("The risk, scored from the questionnaire when the change is submitted.")),
            (nameof(ChangePart.RiskScore), WholeNumber("The questionnaire's score.")),
            (nameof(ChangePart.RiskAnswers), MapOf(RecipeStepSchemaBuilders.String(), "The answers to the risk questionnaire, by question key.")),
            (nameof(ChangePart.Impact), Text("What the change touches and who notices it.")),
            (nameof(ChangePart.Reason), Text("Why the change is made.")),
            (nameof(ChangePart.ImplementationPlan), Text("How it is carried out.")),
            (nameof(ChangePart.BackoutPlan), Text("How it is undone if it fails.")),
            (nameof(ChangePart.TestPlan), Text("How it is checked.")),
            (nameof(ChangePart.PlannedStartUtc), UtcDateTime("When it is planned to start, in UTC.", optional: true)),
            (nameof(ChangePart.PlannedEndUtc), UtcDateTime("When it is planned to end, in UTC.", optional: true)),
            (nameof(ChangePart.ActualStartUtc), UtcDateTime("When the work started, in UTC.", optional: true)),
            (nameof(ChangePart.ActualEndUtc), UtcDateTime("When the work ended, in UTC.", optional: true)),
            (nameof(ChangePart.SubmittedUtc), UtcDateTime("When it was submitted, in UTC.", optional: true)),
            (nameof(ChangePart.CabPolicyId), Text("The approval policy of its CAB, which its approval request follows.")),
            (nameof(ChangePart.ApprovalRequestId), Text("Its approval request.")),
            (nameof(ChangePart.ApprovalOutcome), Choice<ChangeApprovalOutcome>("Where its approval stands.")),
            (nameof(ChangePart.ReviewOutcome), Choice<ChangeReviewOutcome>("How the review judged it, or null before it.", optional: true)),
            (nameof(ChangePart.ReviewNotes), Text("What the review found.")),
            (nameof(ChangePart.IsTemplate), Flag("Whether the ticket is a standard change template, which standard changes are made from and which never moves itself.")),
            (nameof(ChangePart.TemplateId), Text("The template a standard change was made from.")),
            (nameof(ChangePart.CalendarEventId), Text("The change calendar's event of the change.")));
}
