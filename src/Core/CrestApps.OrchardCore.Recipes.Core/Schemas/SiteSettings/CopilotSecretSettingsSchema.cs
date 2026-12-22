using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;

/// <summary>
/// Provides the schema definition for the secrets CopilotSettings uses.
/// </summary>
public sealed class CopilotSecretSettingsSchema : SiteSettingsSchemaBase
{
    /// <summary>
    /// Gets the property name exposed by the <c>Settings</c> recipe step.
    /// </summary>
    public override string Name => "CopilotSecretSettings";

    /// <summary>
    /// Builds the schema for the secrets CopilotSettings uses.
    /// </summary>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("The secrets the GitHub Copilot-style chat experience uses instead of the credentials CopilotSettings holds.")
            .Properties(
                ("ClientSecretSecretName", SecretName("GitHub app client secret")),
                ("ApiKeySecretName", SecretName("provider API key")))
            .AdditionalProperties(false);
}
