using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;

/// <summary>
/// Provides the schema definition for general AI settings.
/// </summary>
public sealed class GeneralAISettingsSchema : SiteSettingsSchemaBase
{
    /// <summary>
    /// Gets the property name exposed by the <c>Settings</c> recipe step.
    /// </summary>
    public override string Name => "GeneralAISettings";

    /// <summary>
    /// Builds the schema for general AI settings.
    /// </summary>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("General configuration for AI services.")
            .Properties(
                ("EnableAnalytics", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Legacy and ignored. AI usage tracking is turned on by enabling the AI Usage Analytics feature.")),
                ("EnableAIUsageTracking", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Legacy and ignored. Kept so a stored value can be read by a migration; AI usage tracking is turned on by enabling the AI Usage Analytics feature.")),
                ("EnablePreemptiveMemoryRetrieval", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Default(true).Description("Whether to enable preemptive memory retrieval for AI sessions.")),
                ("OverrideMaximumIterationsPerRequest", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether to override the default maximum iterations per request.")),
                ("MaximumIterationsPerRequest", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Default(30).Description("The maximum number of tool-call iterations allowed per AI request.")),
                ("OverrideEnableDistributedCaching", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether to override the distributed caching setting.")),
                ("EnableDistributedCaching", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether to enable distributed caching for AI responses.")),
                ("OverrideEnableOpenTelemetry", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether to override the OpenTelemetry setting.")),
                ("EnableOpenTelemetry", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether to enable OpenTelemetry tracing for AI operations.")),
                ("OverrideEnableSensitiveData", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether EnableSensitiveData overrides the configured value.")),
                ("EnableSensitiveData", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether prompts, completions and tool arguments are written to the telemetry. They can hold personal data.")))
            .AdditionalProperties(false);
}
