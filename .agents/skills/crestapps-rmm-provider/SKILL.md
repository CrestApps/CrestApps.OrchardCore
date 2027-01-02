---
name: crestapps-rmm-provider
description: >
  Skill for connecting another remote monitoring and management (RMM) tool to CrestApps.OrchardCore's RMM Integration
  (CrestApps.OrchardCore.Integrations.Rmm and its Abstractions): implementing IRmmProvider (organizations, devices,
  webhook alerts and delivery ids, the webhook signature header and scheme) and registering it with
  services.AddRmmProvider<T>() in its own feature, reading the tool's address and credentials from the connection's
  HTTP API Data Connection (DataConnectorContext, HttpConnectionSettings, secrets), calling it through
  Data Connectors' IDataConnectionHttpSender, turning webhooks into RmmAlertEvent (raise or clear, by alert key), and hearing
  alerts and syncs with IRmmObserver. NinjaOne is the reference provider. Use this skill whenever the request is to
  "add <tool> as an RMM provider", "sync devices from <tool>", "open tickets from <tool> alerts" or extend the RMM
  Integration.
license: Apache-2.0
metadata:
  author: CrestApps Team
  version: "1.0"
---

# Adding an RMM tool to the RMM Integration

The RMM Integration maps a tool's organizations to accounts, syncs its devices into Assets (and counts them as an
agreement quantity), and turns its alerts into one ticket each. The module owns the connections, mappings, device
records, alerts, tickets, the webhook endpoint and its inbox. A **provider** only reads the tool: its organizations,
its devices and the body of its webhooks. `NinjaOneRmmProvider` is the reference provider.

## 1. Register the provider

A provider is its own feature that depends on the RMM Integration, registered with `AddRmmProvider<T>()`:

```csharp
[assembly: Feature(
    Id = RmmConstants.Features.NinjaOne,
    Name = "RMM Integration - NinjaOne",
    Category = "Integrations",
    Dependencies = [RmmConstants.Features.Rmm]
)]

[Feature(RmmConstants.Features.NinjaOne)]
public sealed class NinjaOneStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddRmmProvider<NinjaOneRmmProvider>();
}
```

A provider in another module references `CrestApps.OrchardCore.Integrations.Rmm.Abstractions` and
`CrestApps.OrchardCore.DataConnectors.Core` (for the connection and its sender), never the RMM module. The connection editor lists every registered
provider by `DisplayName`, and stores its `Name` on the `RmmConnection`.

## 2. The contract

| Member | What it does |
| --- | --- |
| `Name` | The technical name kept on each connection (`NinjaOne`); never change it |
| `DisplayName` | A `LocalizationSource` people see (marked `[JsonIgnore]`) |
| `SignatureHeader`, `SignatureScheme` | The request header the webhook's signature or shared key arrives in, and the `IWebhookSignatureValidator` scheme that checks it against the connection's `WebhookSecret` secret (NinjaOne: `X-Webhook-Key` with `SharedKeyWebhookSignatureValidator.SchemeName`) |
| `ListOrganizationsAsync(connection)` | The tool's organizations (clients) as `RmmOrganizationInfo(externalId, name)` |
| `ListDevicesAsync(connection)` | Every device as `RmmDeviceInfo`: `ExternalId`, `ExternalOrganizationId`, `Name`, `DeviceClass`, `SerialNumber`, `Manufacturer`, `Model`, `OperatingSystem`, `LastContactUtc`. Page through the API with a bound on the pages |
| `ReadWebhook(payload)` | One `RmmAlertEvent`, or `null` for a delivery that is not an alert |
| `DeliveryId(payload)` | A stable id of the delivery, so the inbox stores a delivery sent twice once; `null` when the body has none |

`RmmAlertEvent` carries the `AlertKey` (the same for the raise and the clear of one condition, such as NinjaOne's series
id), `Cleared`, `ExternalDeviceId`, `DeviceName`, `ExternalOrganizationId`, `Severity`, `Title`, `Message` and
`OccurredUtc`. The module keeps one alert per open key: a repeat counts as an occurrence, a clear solves the ticket when
the connection says so, and an organization nobody mapped goes to the triage desk.

## 3. The connection

`DataConnectorContext connection` is the connection's HTTP API Data Connection: read its address and client id with
`connection.Connection.GetOrCreate<HttpConnectionSettings>()` and its secrets with `connection.Secrets.Get(...)`
(`HttpAuthenticationSecrets.ClientSecret`). Call the tool only over `https`, with `IDataConnectionHttpSender`:

```csharp
using var document = await sender.SendForJsonAsync(
    new DataConnectionHttpRequest(connection, "v2/organizations") { Settings = settings },
    cancellationToken);
```

It signs in, caches the token, asks for a new one after a `401`, tries again after a `429` or a server error, and refuses
the site's own network. Never build an HTTP client, a token request or a token cache in a provider. Set `Settings` only
when the tool always signs in one way, as NinjaOne does; leave it out to use the connection's saved settings.

## 4. Observers

`IRmmObserver` (`services.AddRmmObserver<T>()`) hears each alert raised (`AlertRaisedAsync`), each alert cleared
(`AlertClearedAsync`) and each device sync (`DevicesSyncedAsync`); the module's workflow events use it. `IRmmAlertService`
and `IRmmSyncService` are the module's services; a provider never calls them.

## 5. Tests

Test against sample payloads written to the shape of the tool's documented API and webhooks, with a fake
`HttpMessageHandler`; no test calls the tool. Cover paging, a raise and a clear of the same key, a delivery that is not an
alert, and a missing or wrong key on the webhook.

## Pitfalls

- Never create tickets, devices or alerts in the provider; return what the tool says and let the module act.
- The alert key must be the same for the raise and the clear, or the ticket never solves.
- Return `null` from `ReadWebhook` for anything the module should ignore, rather than an event without a key.
