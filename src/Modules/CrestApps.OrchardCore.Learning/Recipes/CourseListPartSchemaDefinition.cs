using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Learning.Recipes;

/// <summary>
/// Describes <see cref="CourseListPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class CourseListPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(CourseListPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "Shows published courses on a page of the site, with a link to the course catalog.",
            (nameof(CourseListPart.Heading), Text("The heading over the courses; empty shows none.")),
            (nameof(CourseListPart.CategoryId), Text("The content item id of the category term whose courses are shown, with those of the categories under it; null for every course.")),
            (nameof(CourseListPart.Count), WholeNumber("How many courses are shown, from 1 to 24.")));
}
