using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Json.Schema;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Recipes;

/// <summary>
/// Describes the <see cref="EmailInboundSettings"/> site settings to CrestApps Recipes.
/// </summary>
internal sealed class EmailInboundSettingsSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc />
    public override string Name => nameof(EmailInboundSettings);

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("The inbound email webhook settings: the key every webhook call must carry and the provider signing keys.")
            .Properties(
                (nameof(EmailInboundSettings.WebhookKey), new JsonSchemaBuilder()
                    .Type(SchemaValueType.String | SchemaValueType.Null)
                    .Description("The secret key every inbound email webhook call must carry, protected with the tenant's data protection keys. A clear value does not work, so set it in the admin instead of a recipe.")),
                (nameof(EmailInboundSettings.MailgunSigningKey), new JsonSchemaBuilder()
                    .Type(SchemaValueType.String | SchemaValueType.Null)
                    .Description("The Mailgun HTTP webhook signing key, protected with the tenant's data protection keys. A clear value does not work, so name a secret in 'MailgunSigningKeySecretName' or set it in the admin instead of a recipe.")),
                (nameof(EmailInboundSettings.MailgunSigningKeySecretName), SecretName("Mailgun signing key")),
                (nameof(EmailInboundSettings.AmazonSnsTopicArns), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder().Type(SchemaValueType.String))
                    .Description("The Amazon SNS topics, by ARN, allowed to deliver Amazon SES mail. Empty accepts any topic signed by Amazon SNS that knows the webhook key.")))
            .AdditionalProperties(true);
}
