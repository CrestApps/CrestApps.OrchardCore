using CrestApps.OrchardCore.Learning.Certifications.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Learning.Certifications.Recipes;

/// <summary>
/// Describes <see cref="CompetenciesPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class CompetenciesPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(CompetenciesPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "The competencies a course or a learning path grants on completion: Skills skills given to the learner at a level. A competency framework is a skill category, so a competency is a skill.",
            (nameof(CompetenciesPart.SkillIds), TextList("The ids of the skills granted.")),
            (nameof(CompetenciesPart.Proficiency), WholeNumber("The level, from 1 (trainee) to 5 (expert), the skills are granted at.")));
}
