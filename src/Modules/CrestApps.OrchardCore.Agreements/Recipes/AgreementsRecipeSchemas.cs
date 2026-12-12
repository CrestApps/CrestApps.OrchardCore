using Json.Schema;

namespace CrestApps.OrchardCore.Agreements.Recipes;

/// <summary>
/// The JSON schemas of the parts of an agreement and an agreement type that recipes carry.
/// </summary>
internal static class AgreementsRecipeSchemas
{
    public static JsonSchemaBuilder Entitlements()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Array | SchemaValueType.Null)
            .Items(new JsonSchemaBuilder()
                .Type(SchemaValueType.Object)
                .Properties(
                    ("Id", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The entitlement id, unique within the agreement.")),
                    ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("A name people see.")),
                    ("Kind", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Hours", "Money", "Incidents", "Unlimited").Description("What it gives.")),
                    ("Amount", new JsonSchemaBuilder().Type(SchemaValueType.Number).Minimum(0).Description("Minutes for Hours, an amount for Money, a count for Incidents; per period, or for the whole agreement.")),
                    ("Period", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Term", "Month", "Quarter", "Year").Description("The period the amount is given for.")),
                    ("Rollover", new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object | SchemaValueType.Null)
                        .Properties(
                            ("Mode", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("None", "Carry", "CarryCapped").Description("What happens to an unused amount.")),
                            ("CapPercent", new JsonSchemaBuilder().Type(SchemaValueType.Integer | SchemaValueType.Null).Minimum(1).Maximum(100).Description("The most a period carries, in percent of its allowance.")),
                            ("ExpiresAfterPeriods", new JsonSchemaBuilder().Type(SchemaValueType.Integer | SchemaValueType.Null).Minimum(1).Description("Periods after which a carried amount expires; empty never.")))
                        .Description("What happens to an unused amount at the end of a period.")),
                    ("Purchases", new JsonSchemaBuilder()
                        .Type(SchemaValueType.Array | SchemaValueType.Null)
                        .Items(new JsonSchemaBuilder()
                            .Type(SchemaValueType.Object)
                            .Properties(
                                ("Id", new JsonSchemaBuilder().Type(SchemaValueType.String)),
                                ("Amount", new JsonSchemaBuilder().Type(SchemaValueType.Number).Minimum(0)),
                                ("From", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.Date)),
                                ("To", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.Date)),
                                ("Note", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null)))
                            .AdditionalProperties(true))
                        .Description("Amounts bought on top, each valid for a range of days.")),
                    ("TopUp", new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object | SchemaValueType.Null)
                        .Properties(
                            ("ThresholdPercent", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(1).Maximum(100)),
                            ("Amount", new JsonSchemaBuilder().Type(SchemaValueType.Number).Minimum(0)),
                            ("ValidMonths", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(1)),
                            ("Price", new JsonSchemaBuilder().Type(SchemaValueType.Number).Minimum(0)))
                        .Description("The automatic top-up.")))
                .Required("Kind")
                .AdditionalProperties(true))
            .Description("What the agreement gives: hours, money, incidents or unlimited work.");

    public static JsonSchemaBuilder CoverageRules()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Array | SchemaValueType.Null)
            .Items(new JsonSchemaBuilder()
                .Type(SchemaValueType.Object)
                .Properties(
                    ("Include", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the rule covers (true) or leaves out (false) the work it matches.")),
                    ("WorkRoleIds", new JsonSchemaBuilder().Type(SchemaValueType.Array | SchemaValueType.Null).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The work roles it matches.")),
                    ("TimeStageIds", new JsonSchemaBuilder().Type(SchemaValueType.Array | SchemaValueType.Null).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The Time Tracker stages it matches.")),
                    ("SubjectFilters", new JsonSchemaBuilder()
                        .Type(SchemaValueType.Array | SchemaValueType.Null)
                        .Items(new JsonSchemaBuilder()
                            .Type(SchemaValueType.Object)
                            .Properties(
                                ("Kind", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The filter kind, such as RecordKind, Desk, TicketType or Category.")),
                                ("Values", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The values it matches."))))
                        .Description("Filters on the work's subject.")),
                    ("TimeWindow", new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object | SchemaValueType.Null)
                        .Properties(
                            ("HoursScheduleId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The Business Hours schedule.")),
                            ("Inside", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Inside (true) or outside (false) its open hours.")))
                        .Description("The time window the work starts in.")),
                    ("SiteIds", new JsonSchemaBuilder().Type(SchemaValueType.Array | SchemaValueType.Null).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The sites it matches.")),
                    ("RateCardId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The rate card covered work is priced with.")))
                .AdditionalProperties(true))
            .Description("The rules of the work covered or left out; the most specific matching include rule wins.");
}