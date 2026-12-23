using CrestApps.OrchardCore.Learning.Lti.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Learning.Lti.Recipes;

/// <summary>
/// Describes <see cref="ExternalToolItemPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class ExternalToolItemPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(ExternalToolItemPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "An External tool course item: the registered tool it launches (an LTI resource link) and what the launch adds.",
            (nameof(ExternalToolItemPart.ToolId), Text("The id of the ExternalTool.")),
            (nameof(ExternalToolItemPart.TargetLinkUri), Text("The target link URI of this link, or null for the tool's default.")),
            (nameof(ExternalToolItemPart.CustomParameters), Text("The custom parameters of this link, one name=value per line, added to the tool's.")),
            (nameof(ExternalToolItemPart.ScoreMaximum), DecimalNumber("The maximum score of the link's line item, or null when the link has no line item Learning made for it.", optional: true)),
            (nameof(ExternalToolItemPart.LineItemLabel), Text("The label of the link's line item.")),
            (nameof(ExternalToolItemPart.LineItemResourceId), Text("The resource id the tool gave the line item, if any.")),
            (nameof(ExternalToolItemPart.LineItemTag), Text("The tag the tool gave the line item, if any.")),
            (nameof(ExternalToolItemPart.DeepLinkedContent), Text("The content item JSON of the Deep Linking response that made the link, kept as the tool sent it.")));
}
