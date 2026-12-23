using CrestApps.OrchardCore.Learning.Commerce.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Learning.Commerce.Recipes;

/// <summary>
/// Describes <see cref="LearningProductPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class LearningProductPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(LearningProductPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "What buying a course or a learning path product grants: the item itself, other courses (a bundle), or seats for an account, each with an access length.",
            (nameof(LearningProductPart.Grants), ListOf(Record(
                "One thing a purchase grants.",
                (nameof(LearningProductGrant.Kind), Choice<LearningProductGrantKind>("What is granted.")),
                (nameof(LearningProductGrant.TargetId), Text("The course or path; empty for the item the part is on.")),
                (nameof(LearningProductGrant.AccessDays), WholeNumber("How many days access lasts; empty for good.", optional: true)),
                (nameof(LearningProductGrant.Seats), WholeNumber("How many seats one unit buys, for Seats."))), "The grants; empty grants the course or path the part is on, for oneself.")),
            (nameof(LearningProductPart.EnrollsWithoutKeyOrApproval), Flag("Whether buying the product enrolls people in a course that needs an enrollment key or an approval. A purchase never asks for the key or the approval, so without this a course in either mode is not sold, as a course or as seats.")));
}
