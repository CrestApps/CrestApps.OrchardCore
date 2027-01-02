using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Json.Schema;

namespace CrestApps.OrchardCore.Approvals.Recipes;

/// <summary>
/// Describes <see cref="ApprovalsSettings"/> for the Settings recipe step.
/// </summary>
internal sealed class ApprovalsSettingsSchema : SiteSettingsSchemaBase
{
    public override string Name => nameof(ApprovalsSettings);

    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("The Approve and Reject links of the notices that ask an approver to decide.")
            .Properties(
                ("SendDecisionLinks", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Default(true).Description("Whether the notices carry Approve and Reject links, each made for its approver and used once.")),
                ("DecisionLinkHours", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(1).Maximum(720).Default(ApprovalsSettings.DefaultDecisionLinkHours).Description("How many hours a decision link works.")))
            .AdditionalProperties(true);
}
