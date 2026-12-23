using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Learning.Programs.Recipes;

/// <summary>
/// Describes <see cref="LearningPathPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class LearningPathPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(LearningPathPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "Makes a content item a learning path: ordered course sets. Sets joined by Then make stages that open one after another; inside a stage, sets joined by And all count and sets joined by Or are alternatives (and binds tighter than or).",
            (nameof(LearningPathPart.Sets), ListOf(Record(
                "A set of courses in a learning path.",
                (nameof(LearningPathCourseSet.Id), Text("The id of the set within the path.")),
                (nameof(LearningPathCourseSet.Title), Text("The title shown to learners.")),
                (nameof(LearningPathCourseSet.Connector), Choice<LearningPathConnector>("How this set joins the set before it; ignored for the first set.")),
                (nameof(LearningPathCourseSet.Join), Choice<LearningPathSetJoin>("How many courses of the set must be completed.")),
                (nameof(LearningPathCourseSet.MinimumCount), WholeNumber("The number of courses for AtLeast.")),
                (nameof(LearningPathCourseSet.CourseIds), TextList("The content item ids of the courses."))), "The course sets, in order.")),
            (nameof(LearningPathPart.AllowSelfStart), Flag("Whether a signed-in person can start the path from its page.")));
}
