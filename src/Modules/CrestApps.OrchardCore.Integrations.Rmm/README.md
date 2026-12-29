# RMM Integration

Connects a remote monitoring and management (RMM) tool to the site: the tool's devices are synced to Assets and counted
for agreements, its alerts open one ticket each (with the alert key as the de-duplication key) and clear them, and its
organizations are mapped to accounts. An organization nobody mapped sends its alerts to a configurable triage desk.

| Feature | ID |
| --- | --- |
| RMM Integration | `CrestApps.OrchardCore.Integrations.Rmm` |
| RMM Integration - NinjaOne | `CrestApps.OrchardCore.Integrations.Rmm.NinjaOne` |

- **Menus:** **Settings > Integrations > RMM Connections**, **RMM Account Mappings** and **RMM Alerts**
  (`ManageIntegrations`).
- **Records:** `RmmConnection`, `RmmAccountMapping`, `RmmAlert`, `RmmDevice`, in the `Rmm` collection.
- **Credentials:** an HTTP API data connection (address, OAuth client id and secret); the webhook key is its
  `WebhookSecret` secret, typed or picked from Orchard Core Secrets. Outbound calls go through Data Connectors'
  `IDataConnectionHttpSender`.
- **Webhooks:** `POST /rmm/webhooks/{connectionId}`, signature-checked by the provider's scheme, kept in the provider
  webhook inbox and handled after the response.
- **Sync:** one sync of a connection at a time (a lock on the connection); each tool device id is one active device,
  so a device is counted once for agreements.
- **Extension points:** `IRmmProvider` (`AddRmmProvider<T>`), `IRmmObserver`, `IRmmAlertService`, `IRmmSyncService`.
- **Integrations:** Assets (`IAssetDiscoverySource`, `AffectsAsset` ticket links), Agreements (`RmmDevices`
  quantity source), Tickets, Accounts, recipes, deployments, workflows and the RMM report data source.

See the Technical Manual page **RMM Integration** and the User Manual page **RMM alerts and devices**.
