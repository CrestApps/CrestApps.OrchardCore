using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;

/// <summary>
/// Provides the schema definition for the telephony cost settings: what the phone carrier charges, used to estimate the
/// cost of a call.
/// </summary>
public sealed class TelephonyCostSettingsSchema : SiteSettingsSchemaBase
{
    /// <summary>
    /// Gets the property name exposed by the <c>Settings</c> recipe step.
    /// </summary>
    public override string Name => "TelephonyCostSettings";

    /// <summary>
    /// Builds the schema for the telephony cost settings.
    /// </summary>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("What the phone carrier charges, used to estimate the cost of a call.")
            .Properties(
                ("Currency", new JsonSchemaBuilder().Type(SchemaValueType.String).Pattern("^[A-Za-z]{3}$").Default("USD").Description("The three-letter ISO currency code the carrier's prices are in, such as USD. Defaults to USD.")),
                ("PerMinute", new JsonSchemaBuilder().Type(SchemaValueType.Number).Minimum(0).Default(0).Description("What a minute of a phone call costs with the carrier, in that currency.")))
            .AdditionalProperties(false);
}
