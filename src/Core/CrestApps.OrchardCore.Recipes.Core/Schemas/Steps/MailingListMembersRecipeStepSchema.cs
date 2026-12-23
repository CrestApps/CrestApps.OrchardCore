using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;

/// <summary>
/// Schema for the "MailingListMembers" recipe step of the Mailing Lists module: creates or updates the members of
/// mailing lists, matched by <c>ItemId</c>, then by list and address, with the evidence of their consent. Members are
/// personal data. Importing them sends no e-mail and gives no welcome offer.
/// </summary>
public sealed class MailingListMembersRecipeStepSchema : RecipeStepSchemaBase
{
    /// <summary>
    /// The member of the step that holds the members.
    /// </summary>
    public const string EntriesName = "Members";

    /// <inheritdoc/>
    public override string Name => "MailingListMembers";

    /// <inheritdoc/>
    protected override JsonSchema CreateSchema()
    {
        var contact = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The person's name.")),
                ("Phone", RecordSchemaBuilders.Text("The phone number, in E.164 form.")),
                ("Address", RecordSchemaBuilders.PostalAddress("The postal address.")),
                ("Email", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.Email).Description("The e-mail address.")))
            .Required("Email")
            .AdditionalProperties(true)
            .Description("The person's contact details.");

        var consent = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object | SchemaValueType.Null)
            .Properties(
                ("Text", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The consent text the person agreed to.")),
                ("TextVersion", RecordSchemaBuilders.WholeNumber("The version of the list's consent text the person agreed to.")),
                ("Form", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("Where the person agreed.")),
                ("AgreedUtc", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.DateTime).Description("When the person agreed, in UTC.")),
                ("ClientAddress", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The address the request came from, as an earlier version kept it. New evidence uses 'SignUpAddress'.")),
                ("SignUpAddress", RemoteAddress("The address the sign-up request came from.")),
                ("SignUpUserAgent", RecordSchemaBuilders.Text("The browser of the sign-up request.")),
                ("AddedByUserId", RecordSchemaBuilders.Text("The id of the user who added the person, having confirmed that they hold the person's consent.")),
                ("ConfirmationSentUtc", RecordSchemaBuilders.UtcDateTime("When the last confirmation e-mail of the sign-up was sent, in UTC.", optional: true)),
                ("ConfirmedUtc", RecordSchemaBuilders.UtcDateTime("When the person confirmed the address, in UTC.", optional: true)),
                ("ConfirmedAddress", RemoteAddress("The address the confirming request came from.")),
                ("ConfirmedUserAgent", RecordSchemaBuilders.Text("The browser of the confirming request.")))
            .AdditionalProperties(true)
            .Description("The evidence of the person's consent.");

        return RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", CatalogRecipeStepSchemas.ItemId("member")),
                            ("ListId", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The id of the mailing list.")),
                            ("Contact", contact),
                            ("Status", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Pending", "Subscribed", "Unsubscribed", "Cleaned").Description("The member's state.")),
                            ("Source", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("How the member joined, such as Widget, Admin, Import or Provider.")),
                            ("SourceName", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).MaxLength(64).Description("The name of where the member first signed up, such as footer or blog.")),
                            ("SourceId", RecordSchemaBuilders.Text("The id of the thing the member was added through, such as the sign-up widget's content item id.")),
                            ("UserId", RecordSchemaBuilders.Text("The id of the user who signed up while signed in, when there was one.")),
                            ("EmailVerifiedUtc", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.DateTime).Description("When the person proved they own the address, in UTC.")),
                            ("SubscribedUtc", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.DateTime).Description("When the member was last subscribed, in UTC.")),
                            ("UnsubscribedUtc", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.DateTime).Description("When the member was last unsubscribed or cleaned, in UTC.")),
                            ("StatusChangedUtc", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.DateTime).Description("When the member's state last changed, in UTC.")),
                            ("UnsubscribeReason", RecordSchemaBuilders.Text("Why the member left, when they said or the provider told.")),
                            ("Fields", RecordSchemaBuilders.MapOf(RecipeStepSchemaBuilders.String(), "The member's profile fields that other features fill, by name, such as a welcome code.")),
                            ("Tags", RecordSchemaBuilders.TextList("The member's own tags, such as where an import came from.")),
                            ("Consent", consent),
                            ("ProviderMemberId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The member's id at the list's provider.")),
                            ("Properties", CatalogRecipeStepSchemas.Properties("member")))
                        .Required("ListId", "Contact")
                        .AdditionalProperties(true))
                    .Description("The members to create or update.")),
            ],
            [EntriesName]);
    }

    private static JsonSchemaBuilder RemoteAddress(string description)
        => RecordSchemaBuilders.Record(
            description,
            ("Mode", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Integer).Description("How the address is kept, such as Hashed.")),
            ("Value", RecordSchemaBuilders.Text("The address, as the mode keeps it.")));
}
