using CrestApps.OrchardCore.Memberships.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Json.Schema;

namespace CrestApps.OrchardCore.Memberships.Recipes;

/// <summary>
/// Describes the <c>MembershipSettings</c> member of Orchard Core's <c>Settings</c> recipe step to CrestApps Recipes.
/// </summary>
internal sealed class MembershipSettingsSchema : SiteSettingsSchemaBase
{
    public override string Name => nameof(MembershipSettings);

    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("Which roles a membership purchase may grant.")
            .Properties(
                ("GrantableRoles", new JsonSchemaBuilder().Type(SchemaValueType.Array | SchemaValueType.Null).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The only roles a membership product may put its buyer in. When empty, any role but Anonymous, Authenticated and Administrator may be granted.")))
            .AdditionalProperties(true);
}
