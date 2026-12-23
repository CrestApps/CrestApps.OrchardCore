using CrestApps.OrchardCore.Learning.Coursework.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Learning.Coursework.Recipes;

/// <summary>
/// Describes <see cref="RubricPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class RubricPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(RubricPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "A rubric: criteria, each with levels worth a number of points. A grader picks one level per criterion.",
            (nameof(RubricPart.Criteria), ListOf(Record(
                "One thing a rubric scores.",
                (nameof(RubricCriterion.Id), Text("The id, which a grade's choices refer to.")),
                (nameof(RubricCriterion.Title), Text("The title.")),
                (nameof(RubricCriterion.Description), Text("What the grader looks for.")),
                (nameof(RubricCriterion.Levels), ListOf(Record(
                    "A level of a rubric criterion.",
                    (nameof(RubricLevel.Id), Text("The id, which a grade's choices refer to.")),
                    (nameof(RubricLevel.Title), Text("The title, such as Excellent.")),
                    (nameof(RubricLevel.Points), DecimalNumber("The points the level is worth."))), "The levels, in order."))), "The criteria, in order.")));
}
