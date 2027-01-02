using CrestApps.OrchardCore.ProfessionalServices.Portal.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.ProfessionalServices.Portal.Recipes;

/// <summary>
/// Describes <see cref="ProfessionalServicesPortalAccountPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class ProfessionalServicesPortalAccountPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(ProfessionalServicesPortalAccountPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "What an account shares with its members in the client portal.",
            (nameof(ProfessionalServicesPortalAccountPart.ShareTicketsWithMembers), Flag("Whether the account's members see all its requests, not only their own. Its portal administrators always do.")));
}
