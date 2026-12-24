using CrestApps.OrchardCore.Learning.Coursework.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Learning.Coursework.Recipes;

/// <summary>
/// Describes <see cref="CourseworkPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class CourseworkPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(CourseworkPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "Coursework in a course outline: work a learner hands in as text, files or both, which a grader scores against a rubric or out of a number of points. The instructions are the item's HTML body.",
            (nameof(CourseworkPart.DueUtc), UtcDateTime("When the work is due, in UTC; work handed in after it is marked late. Empty means no due date.", optional: true)),
            (nameof(CourseworkPart.LatePenaltyPercentPerDay), DecimalNumber("The percentage taken off the score for each day, or part of a day, the work is late. Zero means no late penalty.")),
            (nameof(CourseworkPart.MaxLatePenaltyPercent), DecimalNumber("The largest late penalty, as a percentage from 0 to 100.")),
            (nameof(CourseworkPart.CloseAfterDays), WholeNumber("How many whole days after the due date the coursework stops taking work, or null to take late work at any time. Work a grader returned can still be handed in again.", optional: true)),
            (nameof(CourseworkPart.SubmissionType), Choice<CourseworkSubmissionType>("What the learner hands in.")),
            (nameof(CourseworkPart.AllowedExtensions), TextList("The file extensions a learner may hand in, such as .pdf; empty allows any.")),
            (nameof(CourseworkPart.MaxFileSizeMb), WholeNumber("The largest file a learner may hand in, in megabytes.")),
            (nameof(CourseworkPart.MaxFiles), WholeNumber("The most files one submission may have.")),
            (nameof(CourseworkPart.AllowResubmission), Flag("Whether the learner may hand the work in again until it is graded. A grader can always return work for resubmission.")),
            (nameof(CourseworkPart.RubricId), Text("The rubric the work is graded against, or null to grade out of MaxPoints.")),
            (nameof(CourseworkPart.MaxPoints), DecimalNumber("The points the work is graded out of when it has no rubric.")));
}
