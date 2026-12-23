using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Learning.Recipes;

/// <summary>
/// Describes <see cref="AcknowledgementPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class AcknowledgementPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(AcknowledgementPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "The statement a learner confirms on an acknowledgement, such as \"I have read and understood the policy\". The confirmation stores the statement and the content version as they were shown.",
            (nameof(AcknowledgementPart.Statement), Text("The statement the learner confirms.")));
}
