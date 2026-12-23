using CrestApps.OrchardCore.Proposals.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Json.Schema;

namespace CrestApps.OrchardCore.Proposals.Recipes;

internal sealed class ProposalSettingsSchema : SiteSettingsSchemaBase
{
    public override string Name => nameof(ProposalSettings);

    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("How proposals are signed and renewed.")
            .Properties(
                (nameof(ProposalSettings.MasterAgreementDocumentId), new JsonSchemaBuilder().Type(SchemaValueType.String, SchemaValueType.Null).Description("The ID of the waiver document every client signs with their first proposal. Empty asks for none.")),
                (nameof(ProposalSettings.SendRenewalProposals), new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Default(false).Description("Whether a renewal proposal is sent as soon as it is made. Otherwise it stays a draft for someone to check and send.")))
            .AdditionalProperties(true);
}
