using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;

/// <summary>
/// Provides the schema definition for the secrets ClaudeSettings uses.
/// </summary>
public sealed class ClaudeSecretSettingsSchema : SiteSettingsSchemaBase
{
    /// <summary>
    /// Gets the property name exposed by the <c>Settings</c> recipe step.
    /// </summary>
    public override string Name => "ClaudeSecretSettings";

    /// <summary>
    /// Builds the schema for the secrets ClaudeSettings uses.
    /// </summary>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("The secrets the Claude AI chat integration uses instead of the credentials ClaudeSettings holds.")
            .Properties(
                ("ApiKeySecretName", SecretName("Claude API key")))
            .AdditionalProperties(false);
}
