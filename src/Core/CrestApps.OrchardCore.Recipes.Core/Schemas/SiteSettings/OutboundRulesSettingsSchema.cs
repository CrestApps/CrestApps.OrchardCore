using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;

/// <summary>
/// Provides the schema definition for the site's own, stricter values of the outbound rules.
/// </summary>
public sealed class OutboundRulesSettingsSchema : SiteSettingsSchemaBase
{
    /// <summary>
    /// Gets the property name exposed by the <c>Settings</c> recipe step.
    /// </summary>
    public override string Name => "OutboundRulesSettings";

    /// <summary>
    /// Builds the schema for the outbound rules settings.
    /// </summary>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("The site's own limits for outbound calls and texts. They only make the rules of the law stricter. A lawyer's review can't be imported: it is written down on each site.")
            .Properties(
                ("CallingScheduleId", Text("The id of the business hours schedule calls and texts that sell or inform have to keep to. Leave it out to use only the hours of the law.")),
                ("CallingScheduleAtPersonsPlace", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the schedule counts on the person's clock instead of in its own time zone.").Default(true)),
                ("MaximumAttempts", Whole("The most contacts to one number within the window.", 1, 100)),
                ("AttemptWindowHours", Whole("The hours over which contacts are counted.", 1, 2_160).Default(24)),
                ("MaximumAbandonmentPercent", new JsonSchemaBuilder().Type(SchemaValueType.Number).Minimum(0).Maximum(100).Description("The share of abandoned calls, in percent, at which a dialer stops.")),
                ("StopAppliesToEveryChannel", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether a stop by text also ends calls, and a stop by phone also ends texts.").Default(false)),
                ("CallbackRequestDays", Whole("The days a person's request to be called back counts.", 1, 365)),
                ("RegistryCopyDays", Whole("The days a downloaded copy of a do not call registry counts.", 1, 365)),
                ("VerifiedCallerIds", new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder().Type(SchemaValueType.String).Pattern("^\\+[1-9][0-9]{6,14}$"))
                    .Description("Other numbers that may be shown, in the international format, such as +12125550199.")),
                ("HandDialedPurpose", new JsonSchemaBuilder()
                    .Type(SchemaValueType.String)
                    .Enum("Marketing", "Informational", "Transactional")
                    .Description("What the calls and texts a person makes by hand are for.")
                    .Default("Marketing")),
                ("HandDialedPurposeClaimedBy", Text("The id of the user who chose the purpose.")))
            .AdditionalProperties(false);

    private static JsonSchemaBuilder Text(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String).Description(description);

    private static JsonSchemaBuilder Whole(string description, int minimum, int maximum)
        => new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(minimum).Maximum(maximum).Description(description);
}
