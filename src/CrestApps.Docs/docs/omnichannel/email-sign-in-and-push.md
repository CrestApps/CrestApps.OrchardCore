---
sidebar_label: Email Sign-In, Push and Quarantine
sidebar_position: 5
title: Email Mailbox Sign-In, Push Sources and the Inbound Quarantine
description: OAuth 2.0 sign-in of an email address's Microsoft 365 or Google mailbox with XOAUTH2 for IMAP and SMTP, Microsoft Graph and Gmail push as inbound sources, the per-sender throttle and the inbound quarantine.
user_manual:
  - user-manual/email-mailbox-sign-in-and-quarantine
---

| | |
| --- | --- |
| **Feature Name** | Email Mailbox Sign-In (OAuth) |
| **Feature ID** | `CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth` |
| **Feature Name** | Email from Microsoft Graph |
| **Feature ID** | `CrestApps.OrchardCore.Omnichannel.Messaging.Email.MicrosoftGraph` |
| **Feature Name** | Email from Gmail |
| **Feature ID** | `CrestApps.OrchardCore.Omnichannel.Messaging.Email.Gmail` |

These features add to the [email channel](email.md). The sender throttle and the inbound quarantine are part of **Email Messaging Channel** itself.

## Inbound sender throttle

Each email address has a sender limit on its **Email** tab (`EmailAddressSettings.InboundThrottle`: `MaxMessages` in `WindowMinutes`; `0` turns it off, the default). `IInboundSenderThrottle` runs in `EmailInboundReceiver` after the recipient address is found and the loop check passed, before anything is stored: each email from a sender to the address is counted in a sliding window (`EmailInboundSenderWindow`, one record per address and SHA-256 of the sender, changed under a distributed lock), and an email above the limit is quarantined with the cause `SenderThrottled` and the receiver answers `EmailInboundStatus.Quarantined`. Quarantined emails keep counting, so a sender who keeps sending stays held back until the window passes. Idle windows are deleted by the **Email Quarantine Pruning** background task.

## Inbound quarantine

`IEmailQuarantine` holds emails back with a cause (`EmailQuarantineItem`, in the `EmailDelivery` collection): the receiver's own (`SenderThrottled`, holder `Receiver`, with the received `InboundEmail` kept as JSON; files above 5 MB together are left out and the record says so), and other features' (the service desk quarantines automatic mail with the cause `AutomaticMail` and its own holder). **Interaction center** → **Management** → **Email quarantine** lists them (held by default; filter by status and cause) with **Release** and **Dismiss**; it needs **Manage channel endpoints**. A release hands the email back to its holder's `IEmailQuarantineReleaseHandler`; the receiver's receives it again with `IEmailInboundReceiver.ReceiveReleasedAsync`, which skips the throttle. Records older than 30 days are deleted.

| Workflow activity | Kind | What it does |
| --- | --- | --- |
| **Email Quarantined** | Event | Starts when an email is quarantined. Input: `QuarantineItemId`, `AddressId`, `ServiceAddress`, `Sender`, `Subject`, `Cause`, `Status` |
| **Quarantined Email Released or Dismissed** | Event | Starts when one is released or dismissed |
| **Release Quarantined Email** | Task | Releases one by id (outcomes `Done`, `NotReleased`) |
| **Dismiss Quarantined Email** | Task | Dismisses one by id (outcomes `Done`, `NotFound`) |

With Data Pipelines Core on, the **Email** data source has the **Email quarantine** data set (`EmailQuarantine`): one row per quarantined email, without its body, for users with **Manage channel endpoints**. Quarantined emails are operational, personal data that is deleted after 30 days, so they have no recipe or deployment step; the throttle is part of the address's settings, which travel with the address.

## OAuth mailbox sign-in

**Email Mailbox Sign-In (OAuth)** depends on the HTTP connector of [Data Connectors](../modules/data-connectors.md) and on Orchard Core Secrets. An address's **Email** tab gets **Mailbox sign-in** (`EmailAddressSettings.OAuth`, an `EmailOAuthConnection`):

| Setting | Meaning |
| --- | --- |
| **Sign in with** | `Microsoft` (Microsoft identity platform) or `Google` |
| **App registration** | An HTTP API Data Connection whose OAuth 2.0 client id is in its settings and whose client secret is its `ClientSecret` secret. Register the address shown under it as the app's redirect address: `/Admin/omnichannel/email/oauth/callback` on the site |
| **Microsoft tenant** | The tenant id or domain; empty uses `organizations` |
| **Read the mailbox over IMAP with OAuth**, **Send through SMTP with OAuth** | Whether IMAP and SMTP sign in with XOAUTH2 instead of the stored passwords |

**Sign in** (`POST Admin/omnichannel/email/oauth/start/{addressId}`) starts the authorization code flow with PKCE (S256). The state and the verifier travel in a cookie that is good for ten minutes and signed with `SignedTokenService`, never in the address the provider sees; the callback refuses a state that does not match, or that another user started. The code is redeemed at the provider's token endpoint; the refresh token is kept as a text secret of Orchard Core Secrets named `Email.OAuth.{addressId}`, and the mailbox the ID token names is recorded as the address's account. Access tokens are kept in memory only, until a minute before they expire, and a refresh token the provider rotates is kept again.

| Provider | Consent scopes | Token scopes |
| --- | --- | --- |
| Microsoft | `offline_access openid email` and `IMAP.AccessAsUser.All`, `SMTP.Send` (`https://outlook.office.com/`) and `Mail.ReadWrite` (`https://graph.microsoft.com/`), delegated, for the one mailbox that signs in | One resource per token: IMAP, SMTP or Graph |
| Google | `openid email https://mail.google.com/ https://www.googleapis.com/auth/gmail.modify`, with `access_type=offline` and `prompt=consent` so a refresh token is always returned | `https://mail.google.com/` for IMAP and SMTP (XOAUTH2 needs it), `gmail.modify` for the Gmail API |

IMAP and SMTP sign in with `SaslMechanismOAuth2` (`EmailServerConnection.ConnectAsync` with an `EmailOAuthServerSignIn`), as the server's user name when set, otherwise as the signed-in mailbox, and never over a connection that is not secure. The access token opens the whole mailbox, so it only goes to the provider's own mail servers (`EmailOAuthProviders.GetMailHosts`): `outlook.office365.com`, `smtp.office365.com`, `outlook.office.com`, `imap-mail.outlook.com` and `smtp-mail.outlook.com` for Microsoft, and `imap.gmail.com`, `smtp.gmail.com`, their `googlemail.com` names and `smtp-relay.gmail.com` for Google. Saving an address that signs in with OAuth and names another server is refused, from the editor, the API and a recipe alike, and a server that got into the settings some other way is not contacted.

A refresh the provider refuses with `invalid_grant` or `unauthorized_client` (consent revoked, password changed, token expired) turns the sign-in off: `EmailMailboxSyncState.OAuthDisabledUtc` and `OAuthDisabledReason` are set, the mailbox poller skips the address, sending through SMTP fails with the reason, and `IEmailOAuthAlerts` tells the administrators and everyone whose role has the `ManageChannelEndpoints` permission through Orchard Core Notifications (type `EmailSignInStopped`, listed with the other types so a user can switch it off), with a link to the address, and starts the **Email Sign-In Stopped Working** workflow event (input `AddressId`, `ServiceAddress`, `Reason`). Signing in again clears it. Any other failure (the provider unreachable, `temporarily_unavailable`) is retried by the next read. Only the provider's error code is logged or kept; no token, secret or response body is ever written to the log, an exception or the address.

Extend it with `IEmailOAuthProvider` (endpoints and scopes of another provider) and `IEmailOAuthAppCredentialsSource` (where the client id and secret come from). `OAuthRefreshTokenService` ([Data Connectors](../modules/data-connectors.md)) keeps the refresh tokens in Orchard Core Secrets and uses each one once, under a lock, so two servers that read a mailbox at the same time never send a token the provider has already replaced.

## Push sources: Microsoft Graph and Gmail

Both are `IEmailInboundSource` implementations, read by the same `IEmailMailboxPoller` as the IMAP reader: an address whose **Receive mail by** is **Microsoft 365 notifies the site (Microsoft Graph)** or **Gmail notifies the site (Pub/Sub)** is read when the provider pushes a notification, and every 5 minutes besides (`EmailMailboxPoller.PushFallbackInterval`) in case one was lost, under the mailbox's distributed lock. A notification never carries mail the site takes: once checked, it only asks for a background read of its address (`IEmailMailboxPoller.ReadAddressAsync`), and the read fetches the mail with the address's own sign-in. Every email goes through `IEmailInboundReceiver` (source `graph` or `gmail`), so the loop check, the throttle, attachments and the inbox's `Message-ID` deduplication apply, and the source's cursor (`EmailMailboxSyncState.Cursor`) moves only once every email it covers is committed. A failed read keeps the cursor and is retried with the poller's back-off.

### Microsoft Graph

- **Subscription.** On the first read, and again 12 hours before it ends, the site creates or renews a subscription (`changeType: created` on `me/mailFolders('inbox')/messages`, about three days) with a random client state kept protected on the mailbox state. Graph only notifies a public HTTPS address, so the site's **Base URL** must be set; without it the mailbox is read every 5 minutes only.
- **Notifications.** `POST api/omnichannel/email/graph/notifications`: Graph's validation request is answered with its token as plain text. A notification is read only when its `subscriptionId` is one of the site's and its `clientState` matches (compared in constant time); everything else is ignored and answered alike, so a forger learns nothing.
- **Read.** A delta query on the Inbox (`messages/delta?changeType=created`, the first one from now, or from the address's **On first connect** look-back), then `GET me/messages/{id}/$value` for each new message's MIME. Removed messages are skipped. The delta link is stored after each page; an expired one (`410`) starts again from now.

### Gmail

- **Watch.** On the first read, and again a day before its seven days end, the site calls `users.watch` on the Inbox with the address's **Gmail Pub/Sub topic** (`EmailGmailSettings.TopicName`). Allow `gmail-api-push@system.gserviceaccount.com` to publish to the topic, and give it a push subscription to `api/omnichannel/email/gmail/push?key=…`, shown on the address with the site's inbound webhook key.
- **Push.** The call must carry the webhook key (or the endpoint answers `401`); the message's data names the mailbox, which must be the signed-in account of an address that receives from Gmail.
- **Read.** The first read only records the mailbox's current history id. Later reads list `history?historyTypes=messageAdded&labelId=INBOX` from the stored id, fetch each added message with `format=raw`, and store the newest history id once all are committed. A message deleted before it is fetched (`404` on the message) is skipped and the rest of the mail is read. A read takes at most a few pages of history; with more waiting, it stores the id of the last history record it read, and the next read goes on from there. A history id Gmail no longer keeps (`404` on the history list) starts again from now.

### An email that can't be received

An email that can't be fetched, parsed or stored doesn't hold up the mail after it. The read moves past it and remembers it on the mailbox state (`EmailMailboxSyncState.RetryMessageIds`); each later read tries it again before the new mail, five times in all, as the IMAP reader does. After that it is passed over, stays in the mailbox and is written to the site's log as an error with its message identifier. A failure that isn't the email's own ends the read instead, which starts again from the same place later: the provider refuses the sign-in, answers `429` or a `5xx`, or is out of reach. The address shows the reason.

### Size limit

Both endpoints take at most 256 KB, counted while the body is read, so a call that declares no length is held to it too. A larger one is answered `400`.

### Rate limit

Both notification endpoints are in the Rate Limits group `email-push` (`EmailPushEndpoints.RateLimitGroup`): each sending address may post 600 notifications a minute, and more are answered `429` before the key, client state or body is checked. Both features depend on Orchard Core's Rate Limits feature, so the limit always applies; behind a proxy, set up Reverse Proxy so the address is the sender's, not the proxy's. A tenant can add its own policy on the group under **Security > Rate limits**.

Both are built on the providers' documented contracts and tested against recorded payloads; they were not exercised against live tenants.
