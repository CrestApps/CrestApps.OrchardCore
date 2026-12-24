using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Learning.Recipes;

/// <summary>
/// Describes <see cref="CourseOutlinePart"/> to CrestApps Recipes.
/// </summary>
internal sealed class CourseOutlinePartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(CourseOutlinePart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "The ordered sections of a course. Each course item is its own content item contained in the course through Orchard's list part; the outline only orders their ids into sections and says which are required. It is versioned with the course.",
            (nameof(CourseOutlinePart.Sections), ListOf(Record(
                "A section of a course outline.",
                (nameof(CourseSection.Id), Text("The id of the section, unique in the course.")),
                (nameof(CourseSection.Title), Text("The title.")),
                (nameof(CourseSection.Summary), Text("A short summary.")),
                (nameof(CourseSection.ReleaseRules), ListOf(Record(
                    "The settings of one open rule on a course or course item: a release rule or a completion criterion. The name picks the registered rule; the values are its settings as text, so a recipe can carry them.",
                    (nameof(LearningRuleSettings.Name), Text("The name of the registered rule.")),
                    (nameof(LearningRuleSettings.Values), MapOf(RecipeStepSchemaBuilders.String(), "The settings of the rule."))), "The rules that must all be met before the section's items open.")),
                (nameof(CourseSection.Items), ListOf(Record(
                    "A course item in a section of the outline.",
                    (nameof(CourseOutlineItem.ContentItemId), Text("The content item id of the course item.")),
                    (nameof(CourseOutlineItem.Required), Flag("Whether the item counts toward completion."))), "The course items of the section, in order."))), "The sections, in order.")));
}
