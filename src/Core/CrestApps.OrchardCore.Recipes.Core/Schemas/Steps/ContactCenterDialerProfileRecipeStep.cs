using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;

/// <summary>
/// Schema for the "ContactCenterDialerProfile" recipe step — imports outbound dialing configurations that tie a campaign and queue to a dialing mode and provider.
/// </summary>
public sealed class ContactCenterDialerProfileRecipeStep : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => "ContactCenterDialerProfile";

    /// <summary>
    /// Builds the JSON schema for this recipe step.
    /// </summary>
    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        _cached ??= new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const("ContactCenterDialerProfile").Description("Recipe step discriminator. Must be 'ContactCenterDialerProfile'.")),
                ("DialerProfiles", new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", CatalogRecipeStepSchemas.ItemId("dialer profile")),
                            ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("Unique name of the dialer profile.")),
                            ("Description", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("Description of the dialer profile.")),
                            ("Mode", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Manual", "Preview", "Power", "Progressive", "Predictive").Description("Dialing mode that controls pacing and agent reservation behavior.")),
                            ("ProviderName", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("Technical name of the Contact Center voice provider that places calls, or null for the default.")),
                            ("CallsPerAgent", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("Number of calls placed per available agent for power dialing.")),
                            ("MaxAttempts", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("Maximum number of dialing attempts allowed per activity.")),
                            ("RetryDelayMinutes", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("Delay, in minutes, before a no-answer activity is retried.")),
                            ("AnsweringMachineDetection", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Disabled", "Standard", "Premium").Description("Whether Power and Progressive dialing asks the provider to screen out answering machines before connecting an agent. A machine-answered call is hung up and retried.")),
                            ("AnsweringMachineDetectionSeconds", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("The most seconds the provider may take to tell a person from an answering machine, from 2 to 30 (0 for the default of 4). The person who answers hears silence until it decides; when the time is up the agent is connected.")),
                            ("RingTimeoutSeconds", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("Seconds a Power, Progressive or Predictive call rings before it is given up as unanswered, from 15 to 120 (0 for the default of 30). Automated calls never ring for less than 15 seconds.")),
                            ("PreviewOfferTimeoutSeconds", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("Seconds a preview record stays reserved for the agent it is offered to before it goes back to the queue. Zero uses the default.")),
                            ("PreviewExtensionSeconds", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("Seconds each extension adds when a preview agent asks for more time to review a record before it is dialed.")),
                            ("MaxPreviewExtensions", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("How many times one preview offer may be extended.")),
                            ("CallerId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("Caller identifier presented to the customer when supported.")),
                            ("AlwaysUseCallerId", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the caller identifier is presented even for an agent who has their own outbound line; when false, agents with a line call from it.")),
                            ("DefaultRegionCode", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("ISO 3166-1 alpha-2 region a destination is read in when it carries no country calling code.")),
                            ("RespectDoNotCall", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether do-not-call and communication preferences suppress activities.")),
                            ("EnforceCallingWindow", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether calls are restricted by Business Hours schedules.")),
                            ("EnforceAbandonmentCap", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether outbound dialing is gated by a rolling abandonment-rate cap.")),
                            ("MaxAbandonmentRatePercent", new JsonSchemaBuilder().Type(SchemaValueType.Number).Description("Maximum tolerated rolling abandonment rate, expressed as a percentage of calls a live person answered.")),
                            ("AbandonmentSampleFloor", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("Minimum number of live-answered calls that must accumulate in the rolling window before the abandonment rate is enforced.")),
                            ("SafeHarborEnabled", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether an abandoned automated call plays the abandoned-call message instead of being hung up silently. Required when an automated profile enforces the abandonment cap.")),
                            ("SafeHarborMessage", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The abandoned-call message spoken to a person who answered when no agent can be connected. '{company}' is replaced with the site name and '{number}' with the number the call came from.")),
                            ("PredictivePacingModel", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("ReservedPerCall", "OverDial").Description("How a Predictive profile paces its calls: 'ReservedPerCall' reserves an agent for every call; 'OverDial' places more calls than there are free agents, sized from the measured answer rate, and claims a free agent when a person answers, falling back to 'ReservedPerCall' whenever the measurements cannot be trusted. Requires an enforced abandonment cap, the abandoned-call message and a target below the cap. Requires the Contact Center Paced Dialing feature.")),
                            ("TargetAbandonmentRatePercent", new JsonSchemaBuilder().Type(SchemaValueType.Number).Description("Abandonment rate, in percent of calls a person answered, that Predictive over-dialing steers toward. Must be greater than 0 and, for over-dialing, lower than MaxAbandonmentRatePercent.")),
                            ("MaxLinesPerAgent", new JsonSchemaBuilder().Type(SchemaValueType.Number).Description("Most calls Predictive over-dialing may have ringing per free agent, from 1 to 5.")),
                            ("MaxCallsInFlight", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("Most calls a Predictive profile may have in flight for one campaign, from 1 to 1000.")),
                            ("AnswerRateSampleFloor", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("Fewest settled calls the answer rate must be measured from before Predictive over-dialing trusts it, from 10 to 10000.")),
                            ("AnswerRateWindowMinutes", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("Minutes of history the Predictive answer rate is measured over, from 5 to 240.")),
                            ("CreditAgentsFreeingUp", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether Predictive over-dialing also counts agents expected to finish their call and wrap-up before a new call is answered.")),
                            ("FreeUpCreditPercent", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("Percentage, from 0 to 100, of the agents expected to free up that Predictive over-dialing counts when CreditAgentsFreeingUp is true.")),
                            ("ConnectWaitMilliseconds", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("Milliseconds, from 0 to 1500, a person who answered an over-dialed call may wait for an agent to free up before the abandoned-call message plays.")),
                            ("AbandonedRetryRequiresAgent", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether a Predictive call that was abandoned is retried only with an agent reserved for it.")),
                            ("ShowDialProgressToAgent", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the agent's screens show who is being dialed and each step of an automated dial placed for them, rather than only that they are waiting for a connected call.")),
                            ("CallingCalendarId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("Default Business Hours schedule used to evaluate outbound calls.")),
                            ("RegionalCallingCalendarIds", new JsonSchemaBuilder()
                                .Type(SchemaValueType.Object)
                                .AdditionalProperties(new JsonSchemaBuilder().Type(SchemaValueType.String).Description("A Business Hours schedule identifier."))
                                .Description("Region-specific Business Hours schedule overrides keyed by ISO 3166-1 alpha-2 region code.")),
                            ("Enabled", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the dialer profile is enabled.")),
                            ("Properties", CatalogRecipeStepSchemas.Properties("dialer profile")))
                        .Required("Name")
                        .AdditionalProperties(true))
                    .Description("The Contact Center dialer profiles to create or update.")))
            .Required("name", "DialerProfiles")
            .AdditionalProperties(true)
            .Build();

        return ValueTask.FromResult(_cached);
    }
}
