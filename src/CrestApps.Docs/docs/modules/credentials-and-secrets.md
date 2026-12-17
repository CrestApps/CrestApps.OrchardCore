---
sidebar_label: Credentials and secrets
title: Credentials and secrets
description: "Which CrestApps credentials can use an Orchard Core secret, how a setting stores the secret's name, and how to offer the same choice in your own module."
---

The fields that take an API key, a password or a connection string work with the Orchard Core [Secrets](https://docs.orchardcore.net/en/latest/user-manual/settings/secrets/) feature (`OrchardCore.Secrets`). While the feature is enabled, each field listed below offers **User-specified value** or **Use a secret**, so a credential is kept and changed in one place. Without it, the field is a password box and the value is encrypted and kept with the settings, as before. No CrestApps feature needs the Secrets feature for this, and the credentials a site already stores keep working.

When a setting references a secret, its protected value is removed and the secret's name is stored instead. If the Secrets feature is disabled later, the name is kept, the field says which secret it needs, and the credential reads as not entered until the feature is enabled again or a value is typed.

Choosing a secret takes the **View secrets** permission, which **Manage secrets** includes. The picker offers every text secret of the site, so without it someone who may edit a connection's address could send any of them to another server. A person without the permission can still save the page with the secret it already uses, or type a value.

## Fields that can use a secret

| Where | Credentials | Secret name is stored in |
| --- | --- | --- |
| Google Places | API key | `GooglePlacesSettings.ApiKeySecretName` |
| Google Maps, Azure Maps | Key | `GoogleMapsSettings.KeySecretName`, `AzureMapsSettings.KeySecretName` |
| TaxJar | API token | `TaxJarSettings.ApiKeySecretName` |
| EasyPost | API key | `EasyPostSettings.ApiKeySecretName` |
| Stripe | Live and test secret keys and webhook signing secrets | `StripeSettings.LivePrivateSecretSecretName`, `LiveWebhookSecretSecretName`, `TestPrivateSecretSecretName`, `TestWebhookSecretSecretName` |
| Do-not-call registries (Canada, USA) | API key | `CanadaDnclRegistrySettings.ApiKeySecretName`, `UsaFtcDncRegistrySettings.ApiKeySecretName` |
| Phone number verification | AbstractAPI and Veriphone API key; Twilio API key secret and auth token | `ApiKeySecretName`, `ApiKeySecretSecretName`, `AuthTokenSecretName` of each provider's settings |
| Telnyx | API key, TURN credential; SMS API key | `TelnyxSettings.ApiKeySecretName`, `TurnCredentialSecretName`; `TelnyxSmsSettings.ApiKeySecretName` |
| Asterisk | ARI password, TURN shared secret, PJSIP Realtime connection string | `AsteriskSettings.PasswordSecretName`, `TurnSharedSecretSecretName`, `PjsipRealtimeConnectionStringSecretName` |
| Claude, GitHub Copilot | API key; Copilot client secret | `ClaudeSecretSettings.ApiKeySecretName`; `CopilotSecretSettings.ApiKeySecretName`, `ClientSecretSecretName` |
| MCP server | API key | `McpServerSettings.ApiKeySecretName` |
| OpenAI, Azure OpenAI and Azure AI Inference connections | API key | `SecretReferences` in the connection's properties |
| AI data sources (Azure AI Search, Elasticsearch, PostgreSQL) | API keys, password, connection string | `SecretReferences` in the data source's properties |
| Data connections (HTTP API, Elasticsearch, SQL Server) | API key, password, bearer token, client secret | `DataConnection.SecretNames` |
| Tenant onboarding | Connection string for new sites | `SubscriptionOnboardingSettings.ConnectionStringSecretName` |
| Inbound email | Mailgun signing key | `EmailInboundSettings.MailgunSigningKeySecretName` |
| Agent feeds | SFTP password, private key passphrase, feed API keys | `AgentFeedSettings.Sftp.PasswordSecretName`, `PrivateKeyPassphraseSecretName`; `FeedApiTargets[].BearerTokenSecretName` |
| **Send Signed Webhook** workflow task | Signing secret | `SecretName` |

[Plaid](./plaid) and [Mailchimp](./mailing-lists-mailchimp) keep their credentials only in a secret, so they need the feature.

The Twilio SMS webhook and picture messages also read the auth token of Orchard Core's own Twilio settings from the secret those settings name.

## Fields that do not use a secret

- **Private keys in PEM format** (SFTP): the picker and the editor of a text secret are single-line boxes, and a browser removes the line breaks a key needs.
- **The SMTP and IMAP passwords of a business email address**: each is sealed to the server and user name it was typed for, so a person who may edit addresses can't send it to another server. The name of a secret could not be sealed that way.
- **AI deployments with their own connection, MCP and A2A connections, FTP and SFTP sources, and AI tool instances**: CrestApps.Core reads their credentials itself and has no place for the name of a secret.
- **Values people choose or the site makes**, such as PINs, access codes, webhook keys and generated API keys.

## Recipes and deployment

A secret's name is not a secret: deployment plans export it, and never the value. In a recipe, create the secret with the `Secrets` step and set the name. In the provider steps (`StripeSettings`, `TelnyxSettings`, `TelnyxSmsSettings`, `AsteriskSettings`), a clear-text value replaces the reference, and a step without a name keeps the one the site has. Orchard Core's `Settings` step replaces the whole settings object, so list the name there with the other settings.

## Offering the choice in your module

Keep the protected property and add a `{Property}SecretName` property next to it. `StoredSecret` (`CrestApps.OrchardCore.Core`) holds the two together.

```csharp
// The view model: public SecretInputViewModel ApiKey { get; set; }

// Edit
model.ApiKey = new StoredSecret(settings.ApiKey, settings.ApiKeySecretName).ToInput();

// Update: protects a new value, keeps the stored one when blank, or stores the secret's name.
(settings.ApiKey, settings.ApiKeySecretName) = await _serviceProvider.ApplySecretAsync(
    MySettings.ProtectionPurpose,
    new StoredSecret(settings.ApiKey, settings.ApiKeySecretName),
    model.ApiKey,
    context.Updater.ModelState,
    $"{Prefix}.{nameof(model.ApiKey)}");

// Read
var apiKey = await _serviceProvider.ReadSecretAsync(
    MySettings.ProtectionPurpose,
    new StoredSecret(settings.ApiKey, settings.ApiKeySecretName),
    _logger);
```

In the view, after `@addTagHelper *, OrchardCore.Secrets.Abstractions` in `_ViewImports.cshtml`:

```html
<secret-input asp-for="ApiKey" secret-name="MyService.ApiKey" />
```

- Apply a credential only while its field is on screen. A hidden field whose secret was deleted would otherwise stop the page from saving.
- Always save through `ApplySecretAsync`, not Orchard Core's `UpdateAsync`: it checks the **View secrets** permission.
- `ReadSecret` is for an `IConfigureOptions<T>`, which can't wait asynchronously. `ReadRequiredSecretAsync` throws when there is no credential.
- For a record whose metadata type belongs to CrestApps.Core, keep the name with `SetSecretName` and read it with `GetStoredSecret`.
- Describe the property to recipes with `SecretName("…")` of `SiteSettingsSchemaBase`.
