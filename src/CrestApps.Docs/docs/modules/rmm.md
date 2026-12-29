---
sidebar_label: RMM Integration
title: RMM Integration
description: "Connect a remote monitoring and management (RMM) tool: devices sync to Assets and count as agreement quantities, alerts open tickets once per alert, clear (and optionally solve) them, and organizations map to accounts."
user_manual:
  - user-manual/service-desk/rmm-alerts
---

| Feature | Feature ID | What it adds |
| --- | --- | --- |
| **RMM Integration** | `CrestApps.OrchardCore.Integrations.Rmm` | RMM connections, account mappings and alerts under **Settings** → **Integrations**, the webhook endpoint, device sync, the `ManageIntegrations` permission, recipe and deployment steps, workflow events and tasks, and the RMM report data source. With Assets Discovery on, devices are an asset discovery source and alert tickets are linked to the device's asset; with Agreements on, device counts are an agreement quantity source. Depends on Accounts, HTTP API data connections, Resources (its admin list filters), Tickets, the provider webhook inbox and Rate Limits. |
| **RMM Integration - NinjaOne** | `CrestApps.OrchardCore.Integrations.Rmm.NinjaOne` | The NinjaOne provider: organizations and devices from its public API (v2) with OAuth client credentials, and its condition webhooks as alerts. |

RMM Integration owns the connection to a monitoring tool and the records that tie the tool to the site. Devices become assets through Assets, alerts become tickets through Tickets, credentials are a Data Connectors connection, webhooks go through the Webhooks provider inbox, and device counts are an Agreements quantity source. It keeps none of those itself.

## Records

All in the `Rmm` collection, as catalogs:

- `RmmConnection` (`RmmConnectionIndex`): name, provider, the HTTP API data connection, on or off, the desk of mapped alerts, the triage desk, whether a clear solves the ticket, the asset type of new devices, and the last sync and its error.
- `RmmAccountMapping` (`RmmAccountMappingIndex`): a connection, the tool's organization id and name, the account, and an optional desk. One mapping per organization.
- `RmmAlert` (`RmmAlertIndex`, which also indexes the title and device name the alert list searches; migration 2 adds the columns and indexes the alerts kept so far again): connection, alert key, `Open` or `Cleared`, device, organization, account, severity, title, message, ticket, occurrences, whether the clear solved the ticket, raised, last seen and cleared times.
- `RmmDevice` (`RmmDeviceIndex`): connection, the tool's device id and organization, account, name, class, serial number, manufacturer, model, operating system, asset, last contact, last sync, active.

## Rules

- **One ticket per alert.** An alert is keyed by the provider's alert key (for NinjaOne, the condition's series id). While an alert with that key is open, the tool raising it again only counts an occurrence. The alert is saved in the commit of its ticket, so a delivery handled again after the site stopped finds it. A webhook delivered twice is kept once by the provider webhook inbox (its delivery id is the provider's activity id, else a hash of the body). Alerts of one key are handled under a lock.
- **Desks.** A mapped organization's alerts go to its mapping's desk, else the connection's desk, else the triage desk, with the mapping's account. An organization nobody mapped goes to the triage desk without an account.
- **Clear.** A clear closes the open alert. With **Solve the ticket when the alert clears**, its ticket is moved to the first **Solved** status (by order) as the site, unless someone already solved or closed it. A clear with no open alert is ignored.
- **Sync.** **Sync devices now**, or asset discovery, lists the tool's devices: each is kept as an `RmmDevice` with its organization's account; a device the tool no longer lists stays, marked inactive. A sync holds a lock on its connection (`rmm-sync:{connection id}`), so a click on **Sync devices now** while the scheduled sync runs stores each device once; the second one says another sync is running. A device id stored twice before is kept active once, and its other copies are marked inactive, so agreements count it once. Each organization nobody mapped gets one triage ticket asking to map it (an alert keyed `unmapped-organization:{id}`), cleared once it is mapped.
- **Assets.** Through Assets Discovery, each device is a discovered asset keyed `{connection}:{device}`, of the connection's asset type, owned by the account when mapped. An alert's ticket is linked to the device's asset as `AffectsAsset`.
- **Agreements.** The `RmmDevices` quantity source counts the active devices of the agreement's account.
- **Credentials.** The tool's address, OAuth client id and client secret are an HTTP API data connection. The webhook key is its `WebhookSecret` secret: the connection's editor takes a typed key, kept encrypted, or the name of a secret of Orchard Core Secrets, and can remove it. The key belongs to the data connection, so a key entered without one is an error, and choosing another data connection leaves both keys as they are unless a new one is entered. The `RmmConnections` recipe and deployment steps hold no credentials.
- **Outbound.** Calls to the tool go through Data Connectors' `IDataConnectionHttpSender`, with the data connection's address, headers, timeout and credentials. It keeps the OAuth token until shortly before it expires, asks for a new one once after a `401`, tries again after a `429`, a server error or a lost connection, and refuses the site's own network. Only `https` addresses are called. For NinjaOne, the token address (`/ws/oauth/token`) and the scope (`monitoring`) are filled in when the data connection leaves them empty, and the client id and secret always go in the request body, whatever sign-in the data connection chooses.
- **Inbound.** `POST /rmm/webhooks/{connectionId}` (anonymous, at most 256 KB) checks the provider's signature (for NinjaOne, the shared key in the `X-Webhook-Key` header) against the webhook key, keeps the delivery in the inbox and answers at once; the alert is handled after the response, and retried by the inbox when it fails. A missing key, a wrong one or a connection that is off is refused.

## Extending

A provider implements `IRmmProvider` (`ListOrganizationsAsync`, `ListDevicesAsync`, `ReadWebhook`, `DeliveryId`, its signature header and scheme) and is registered with `services.AddRmmProvider<TProvider>()` in its own feature. `IRmmObserver` (`services.AddRmmObserver<T>()`) hears each raised and cleared alert and each sync.

A provider calls its tool with `IDataConnectionHttpSender` (`CrestApps.OrchardCore.DataConnectors.Core`), never with an HTTP client and a token cache of its own. See [Call a connection's API from another module](data-connectors.md#call-a-connections-api-from-another-module).

## Data portability and automation

| Item | Name |
| --- | --- |
| Recipe steps | `RmmConnections`, `RmmAccountMappings` |
| Deployment steps | RMM Connections, RMM Account Mappings |
| Workflow events | RMM Alert Raised, RMM Alert Cleared, RMM Devices Synced, RMM Connection Changed, RMM Account Mapping Changed |
| Workflow tasks | Sync RMM Devices, Map RMM Organization |
| Report data source | RMM (data sets `RmmAlerts` and `RmmDevices`) |

## Permissions

| Permission | Grants |
| --- | --- |
| `ManageIntegrations` | Manage integrations, their mappings and their logs: the RMM connections, mappings and alerts pages and the RMM data sets. Security critical. Defined in `CrestApps.OrchardCore.DataConnectors.IntegrationPermissions` for every integration, and provided once by `IntegrationPermissionsProvider` (`services.AddIntegrationPermissions()` in DataConnectors.Core) however many integrations are on. |

## Testing

The NinjaOne provider is tested against sample payloads written to the shape of its documented API and webhooks; no test calls the tool.
