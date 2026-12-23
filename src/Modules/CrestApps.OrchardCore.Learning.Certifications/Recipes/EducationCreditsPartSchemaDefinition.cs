using CrestApps.OrchardCore.Learning.Certifications.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Learning.Certifications.Recipes;

/// <summary>
/// Describes <see cref="EducationCreditsPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class EducationCreditsPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(EducationCreditsPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "The education credits a course, a learning path or other learning awards on completion.",
            (nameof(EducationCreditsPart.Awards), ListOf(Record(
                "An amount of a credit type awarded on completion.",
                (nameof(EducationCreditAward.CreditTypeId), Text("The credit type.")),
                (nameof(EducationCreditAward.Amount), DecimalNumber("The amount.")),
                (nameof(EducationCreditAward.ValidityMonths), WholeNumber("How many months the credits count; null for good.", optional: true))), "The credits awarded.")));
}
