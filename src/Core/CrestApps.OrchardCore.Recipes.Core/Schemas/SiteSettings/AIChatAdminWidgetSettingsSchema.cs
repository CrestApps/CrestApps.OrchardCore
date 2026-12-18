using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;

/// <summary>
/// Provides the schema definition for AI chat admin widget settings.
/// </summary>
public sealed class AIChatAdminWidgetSettingsSchema : SiteSettingsSchemaBase
{
    /// <summary>
    /// Gets the property name exposed by the <c>Settings</c> recipe step.
    /// </summary>
    public override string Name => "AIChatAdminWidgetSettings";

    /// <summary>
    /// Builds the schema for AI chat admin widget settings.
    /// </summary>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("Configuration for the AI chat widget displayed in the admin dashboard.")
            .Properties(
                ("ProfileId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The AI profile identifier used by the admin chat widget.")),
                ("MaxSessions", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("The maximum number of concurrent chat sessions allowed.").Default(10)),
                ("MessageCount", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(1).Maximum(100).Description("How many messages the widget loads at a time: the newest ones when it opens, and about as many older ones each time the user scrolls up.").Default(10)),
                ("PrimaryColor", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The primary color for the chat widget UI.").Default("#41b670")),
                ("DisplayMode", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Floating", "Offcanvas").Default("Floating").Description("How the widget is shown: a floating window next to its button, or a full-height side panel (offcanvas) docked to the edge of the screen.")),
                ("SendPageContext", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the widget tells the AI which page the user is on with each message: the page title and address, the selected text, the content item being edited and the site.").Default(true)))
            .AdditionalProperties(false);
}
