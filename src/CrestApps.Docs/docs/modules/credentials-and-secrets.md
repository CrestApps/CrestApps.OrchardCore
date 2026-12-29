---
sidebar_label: Credentials and secrets
title: Credentials and secrets
description: "Which CrestApps credentials can use an Orchard Core secret, how a setting stores the secret's name, and how to offer the same choice in your own module."
---

The fields that take an API key, a password or a connection string work with the Orchard Core [Secrets](https://docs.orchardcore.net/en/latest/user-manual/settings/secrets/) feature (`OrchardCore.Secrets`). While the feature is enabled, each field listed below offers **User-specified value** or **Use a secret**, so a credential is kept and changed in one place. Without it, the field is a password box and the value is encrypted and kept with the settings, as before. No CrestApps feature needs the Secrets feature for this, and the credentials a site already stores keep working.

When a setting references a secret, its protected value is removed and the secret's name is stored instead. If the Secrets feature is disabled later, the name is kept, the field says which secret it needs, and the credential reads as not entered until the feature is enabled again or a value is typed.

Choosing a secret takes the **View secrets** permission, which **Manage secrets** includes. The picker offers every text secret of the site, so without it someone who may edit a connection's address could send any of them to another server. A person without the permission can still save the page with the secret it already uses, or type a value, as long as the record stays on the same server (see [When a record moves to another server](#when-a-record-moves-to-another-server)). The AI knowledge API (`api/ai/v1/data-sources` and `api/ai/v1/file-sources`) asks for the same permission when a call names a secret the record does not use yet, or moves a record that uses one to another server.

A secret that is deleted or can't be read is never replaced by the value the settings or the record stored before: a connection or a tool goes on without the credential, an AI deployment does not run, a Mailgun webhook call is refused because its signature can't be checked, and the log says which secret is missing.

## When a record moves to another server

A credential stays with the server it was entered for, whether the record stores its value or the name of a secret. Otherwise, a person who may edit a connection, but does not know its key, could read the key on a server of their own. This holds for AI provider connections, AI deployments, AI data sources, file sources and MCP resources, MCP and A2A connections, tool instances, data connections, and the Claude and Copilot settings. Another scheme, host or port is another server; another path is not. A connection also moves when it changes to another AI provider, or starts to sign in with OAuth 2.0, because its credential then goes to the token endpoint.

- **In an editor**, a stored value has to be entered again. Keeping the secret takes the **View secrets** permission, because it is the same as choosing the secret for the new server.
- **In a recipe**, a step that moves the record without giving the value, or naming the secret again, removes both and logs a warning. An AI provider connection that needs a key is not moved without one: the step reports that the key is required and leaves the connection as it was. The `Settings` step does the same for the Claude and Copilot settings: when it changes their base URL, name the secret again in `ClaudeSecretSettings` or `CopilotSecretSettings`, in the same step. This needs the Claude or Copilot feature to be on before the recipe starts: while it is off, or when the same recipe turns it on, the secret stays, so check the base URL of the settings when you turn the feature on.
- **In the knowledge API**, a call that moves the record is refused until it sends the value again, or, for a secret, unless the caller has **View secrets**.
- **In a chat with the AI Agent**, the tools refuse the change and tell the person to make it on the page.

## When a secret changes

Most credentials are read each time they are used, so a changed secret is used from the next call. The MCP server's API key is read again every 5 seconds, because anyone can send a key to check: the old key stops working within 5 seconds of the secret changing, without saving the settings again.

Some providers keep the credential in memory after its first use:

| Provider | To use the changed secret |
| --- | --- |
| Stripe, TaxJar, Telnyx (voice and SMS), GitHub Copilot | Open its settings page and save it |
| Asterisk | Nothing for calls. The listener for call events keeps the password it connected with until the site restarts |

When the secret can't be read, because its store doesn't answer or it was deleted, Stripe, TaxJar, Telnyx and GitHub Copilot read it again after 30 seconds, without saving anything.

## Removing a credential

A credential that is optional, such as the passphrase of a private key or the password of a proxy, has a **Remove** check box while one is stored. It removes the value, or the reference to the secret; the secret itself stays. Use it too when the secret was deleted and the credential isn't needed any more, because the page asks for another secret or a value otherwise.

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
| MCP server | API key. A value typed on the settings page is kept only as its hash | `McpServerSettings.ApiKeySecretName` |
| OpenAI, Azure OpenAI and Azure AI Inference connections | API key | `SecretReferences` in the connection's properties |
| AI data sources (Azure AI Search, Elasticsearch, PostgreSQL) | API keys, password, connection string | `SecretReferences` in the data source's properties |
| AI deployments with their own connection (Azure Speech, ElevenLabs, Cartesia) | API key | `SecretReferences` in the deployment's properties |
| MCP (SSE) and A2A connections | API key, password, OAuth 2.0 client secret, client certificate and its password | `SecretReferences` in the connection's properties |
| FTP and SFTP file sources and MCP resources | Password, private key passphrase, proxy password | `SecretReferences` in the record's properties |
| HTTP API tool instances | API key, bearer token, password, client secret | `SecretReferences` in the tool instance's properties |
| Algolia documentation tool instances | Search-only API key | `SecretReferences` in the tool instance's properties |
| Data connections (HTTP API, Elasticsearch, SQL Server) | API key, password, bearer token, client secret | `DataConnection.SecretNames` |
| Tenant onboarding | Connection string for new sites | `SubscriptionOnboardingSettings.ConnectionStringSecretName` |
| Inbound email | Mailgun signing key | `EmailInboundSettings.MailgunSigningKeySecretName` |
| Accounting Sync | Webhook key | `AccountingSyncSettings.WebhookKeySecretName` |
| Agent feeds | SFTP password, private key passphrase, feed API keys | `AgentFeedSettings.Sftp.PasswordSecretName`, `PrivateKeyPassphraseSecretName`; `FeedApiTargets[].BearerTokenSecretName` |
| **Send Signed Webhook** workflow task | Signing secret | `SecretName` |

[Plaid](./plaid.md) and [Mailchimp](./mailing-lists-mailchimp.md) keep their credentials only in a secret, so they need the feature.

The Twilio SMS webhook and picture messages also read the auth token of Orchard Core's own Twilio settings from the secret those settings name.

## Fields that do not use a secret

- **Private keys in PEM format** (SFTP, and OAuth 2.0 with a private key JWT): the picker and the editor of a text secret are single-line boxes, and a browser removes the line breaks a key needs.
- **The SMTP and IMAP passwords of a business email address**: each is sealed to the server and user name it was typed for, so a person who may edit addresses can't send it to another server. The name of a secret could not be sealed that way.
- **The secret parameters of an AI tool instance**: CrestApps.Core reads their values itself.
- **Values people choose or the site makes**, such as PINs, access codes, webhook keys and generated API keys.

## Recipes and deployment

A secret's name is not a secret: deployment plans export it, and never the value. In a recipe, create the secret with the `Secrets` step and set the name. In the provider steps (`StripeSettings`, `TelnyxSettings`, `TelnyxSmsSettings`, `AsteriskSettings`), a clear-text value replaces the reference, a name replaces the value the site stored, and a step with neither keeps what the site has. Create the secret on the other site before you import a plan that names it. Orchard Core's `Settings` step replaces the whole settings object, so list the name there with the other settings. For a record that keeps `SecretReferences`, a step that brings a value for a credential and names no secret for it replaces the reference, and a step that names a secret removes the value the record stored. Naming a secret for one credential keeps the secrets of the others. A step that does neither, or leaves the value empty, keeps what the record has while it stays on the same server. In the recipe of a tool instance, a provider connection or a deployment, `null` removes the value.

The deployment steps leave out or blank credentials, because another site couldn't read them: enter them again after you import a plan on a new site, or name a secret. Encrypted text in a recipe, such as from an export of an earlier version, is not accepted as a credential.

When a step changes the address of a record, the credential goes where it was entered for, and nowhere else:

- **MCP and A2A connections, and FTP and SFTP MCP resources:** a step that moves the record to another server and brings no credential removes the stored one, and the name of its secret, so neither is sent to that server. A credential for an OAuth 2.0 token endpoint also goes when that endpoint moves, the custom headers of an A2A connection when its endpoint moves, and an SFTP credential when the proxy changes. A step without the endpoint or host changes only the settings it brings, for a resource only while its FTP or SFTP feature is enabled. One that has it replaces the others, and only a credential it leaves out is kept, together with the custom headers of an A2A connection, which a deployment plan leaves out. When a connection is left without the credential its sign-in needs, the step saves the new address and reports an error, so enter the credential on the connection's page.
- **Other records**, such as file sources, provider connections, deployments, tool instances and AI data sources, lose the stored credential in the same way when the step moves them and doesn't bring it again.

```json
{
  "name": "McpConnection",
  "Connections": [
    {
      "DisplayText": "Orders",
      "Source": "sse",
      "Properties": {
        "SseMcpConnectionMetadata": {
          "Endpoint": "https://mcp.example.com/sse",
          "AuthenticationType": "ApiKey"
        },
        "SecretReferences": { "Names": { "ApiKey": "McpConnection.ApiKey" } }
      }
    }
  ]
}
```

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
<span asp-validation-for="ApiKey" class="text-danger"></span>
```

- Apply a credential only while its field is on screen. A hidden field whose secret was deleted would otherwise stop the page from saving.
- Always save through `ApplySecretAsync`, not Orchard Core's `UpdateAsync`: it checks the **View secrets** permission, and it reports an error on the field itself, so the view needs the `asp-validation-for`.
- `ReadSecretAsync` returns nothing both when no credential is stored and when it can't be read. Code that checks something with the credential, such as the signature of a webhook call, must refuse when `StoredSecret.IsSet` is true and nothing is returned. `ReadRequiredSecretAsync` throws instead.
- `ReadSecret` is for an `IConfigureOptions<T>`, which can't wait asynchronously. Options keep the credential until they are refreshed, so request the update on every save of a page that references a secret, also when nothing on it changed. Read the credential with `ReadOptionsSecret<TOptions>` and register `AddSecretOptionsCache<TOptions>()`, so a secret that couldn't be read once is read again. Don't keep a credential that lets others in, such as the key of an API, in options: read it for each call.
- For a record whose metadata type belongs to CrestApps.Core, keep the name with `SetSecretName` and read it with `GetStoredSecret`. CrestApps.Core asks `SecretCredentialReader` for the credentials it reads itself, which looks the name up under the credential's own name, such as `ApiKey`. Register `ImportedCredentialHandler<T>` for the record, so a recipe can replace a secret with a value.
- When the same editor changes the address the credential is sent to, save it with `CredentialEditor.ApplySecretAsync` and tell it whether the address moved. In a catalog handler, call `RemoveMovedSecretNames` when a recipe moves the record.
- Give an optional credential a check box and pass it to `ApplySecretAsync` as `remove`. Without one, it can't be removed once it uses a secret.
- A tool or an API that changes an address must count a referenced secret as a stored credential, and `ReferencesOtherSecretsThan` tells whether posted data names a secret that takes the permission.
- Describe the property to recipes with `SecretName("…")` of `SiteSettingsSchemaBase`.
