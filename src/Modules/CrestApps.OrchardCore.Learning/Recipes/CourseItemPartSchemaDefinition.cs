using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Learning.Recipes;

/// <summary>
/// Describes <see cref="CourseItemPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class CourseItemPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(CourseItemPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "Marks a content type as a course item: its kind, how it is completed, whether it is graded, whether it is a free preview and the rules that open it. Any content type can carry it; the kind is registered with AddCourseItemKind.",
            (nameof(CourseItemPart.Kind), Text("The kind, such as Page, Video or Quiz.")),
            (nameof(CourseItemPart.CompletionMode), Text("How the item is completed, one of the modes its kind supports.")),
            (nameof(CourseItemPart.MinimumMinutes), WholeNumber("The minimum time on the item, in minutes, for the MinimumTime completion mode.", optional: true)),
            (nameof(CourseItemPart.EstimatedMinutes), WholeNumber("The estimated time the item takes, in minutes.", optional: true)),
            (nameof(CourseItemPart.Gradable), Flag("Whether the item's score counts toward the course grade.")),
            (nameof(CourseItemPart.Weight), DecimalNumber("The weight of the item's score in the course grade.")),
            (nameof(CourseItemPart.GradeCategoryId), Text("The gradebook category of the course the item counts in, one of GradeCategories, or null for none.")),
            (nameof(CourseItemPart.PassMark), DecimalNumber("The score, as a percentage, that passes the item for the Passed completion mode.", optional: true)),
            (nameof(CourseItemPart.FreePreview), Flag("Whether anyone, enrolled or not, can open the item.")),
            (nameof(CourseItemPart.AllowSelfReported), Flag("Whether a result the browser reports counts toward a certification. Off by default.")),
            (nameof(CourseItemPart.SourceIdentifier), Text("Where the item was imported from, such as moodle:1a2b3c4d:course:12:cm:345, so importing it again updates it; null for an item made on the site.")),
            (nameof(CourseItemPart.ReleaseRules), ListOf(Record(
                "The settings of one open rule on a course or course item: a release rule or a completion criterion. The name picks the registered rule; the values are its settings as text, so a recipe can carry them.",
                (nameof(LearningRuleSettings.Name), Text("The name of the registered rule.")),
                (nameof(LearningRuleSettings.Values), MapOf(RecipeStepSchemaBuilders.String(), "The settings of the rule."))), "The rules that must all be met before the item opens.")));
}
