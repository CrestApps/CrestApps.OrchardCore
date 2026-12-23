using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;

/// <summary>
/// Provides the schema definition for robots settings.
/// </summary>
public sealed class RobotsSettingsSchema : SiteSettingsSchemaBase
{
    /// <summary>
    /// Gets the property name exposed by the <c>Settings</c> recipe step.
    /// </summary>
    public override string Name => "RobotsSettings";

    /// <summary>
    /// Builds the schema for robots settings.
    /// </summary>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("Configuration for the robots.txt file generation.")
            .Properties(
                ("AllowAllAgents", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the generated robots.txt file has a group for all user agents ('User-agent: *').").Default(true)),
                ("DisallowAdmin", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the group for all user agents disallows the admin area.").Default(true)),
                ("AdditionalRules", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("Additional rules, written as in a robots.txt file. The rules of a user agent are merged into its group, for example 'User-agent: GPTBot\\nDisallow: /'.")))
            .AdditionalProperties(false);
}
