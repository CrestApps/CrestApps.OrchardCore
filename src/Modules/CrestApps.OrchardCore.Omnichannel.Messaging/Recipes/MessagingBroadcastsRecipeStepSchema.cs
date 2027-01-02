using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Recipes;

/// <summary>
/// Describes the <c>MessagingBroadcasts</c> recipe step to CrestApps Recipes.
/// </summary>
internal sealed class MessagingBroadcastsRecipeStepSchema : RecordsRecipeStepSchemaBase
{
    public override string Name => MessagingBroadcastsStep.StepKey;

    protected override string EntriesName => MessagingBroadcastsStep.EntriesName;

    protected override string Description => "Creates or updates messaging broadcasts, matched by ItemId. A new broadcast is always a draft, and a broadcast that is queued or sent is left as it is, so a recipe never sends a message.";

    protected override string EntryDescription => "A message to send to many recipients from one address.";

    protected override IEnumerable<string> RequiredEntryProperties => ["Name", "Channel", "ServiceAddress", "Body"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetEntryProperties()
        =>
        [
            ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The name of the broadcast.")),
            ("Channel", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The channel the broadcast is sent on, such as 'sms' or 'email'.")),
            ("ServiceAddress", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The address the broadcast is sent from, such as the business phone number.")),
            ("Subject", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The subject line sent to every recipient, on a channel that has one, such as email.")),
            ("Body", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The message.")),
            ("ContactPurpose", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("What the texts are for: 'Marketing' (the default, with the strictest rules), 'Informational' or 'Transactional'.")),
            ("ContactPurposeSetBy", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The id of the user who said that the texts are not marketing.")),
            ("Recipients", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The addresses the message goes to, unless it goes to an audience.")),
            ("AudienceProvider", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The audience the message goes to instead of recipients, such as MailingList.")),
            ("AudienceId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The id of the audience, such as the mailing list's.")),
            ("OwnerAgentId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The user id of the agent who owns the replies.")),
        ];
}
