# Outbound Rules

The one check every outbound call and text passes: may this number be contacted, for this purpose, by this path, now? It answers from the dated calling rules of the United States, each state and Canada, what the person agreed to or stopped, and the site's own stricter values, and keeps every answer with its evidence.

## Features

| Feature | Id | Description |
| --- | --- | --- |
| Outbound Rules | `CrestApps.OrchardCore.OutboundRules` | Dependency only. The check, its rules and their reviews, the decisions, the pages to check a number or a campaign, the settings, report data and AI tools. |

## Dependencies

Enabling the feature enables Business Hours, Consent Records and Phone Numbers. Telephony, the Contact Center, Omnichannel, Messaging over SMS, Dispatch's visit notices and the AI agent's texts depend on it and turn it on.

## Installation

Reference the `CrestApps.OrchardCore.OutboundRules` package (it comes with the modules above and with `CrestApps.OrchardCore.Cms.Core.Targets`).

## Configuration

**Settings** → **Outbound rules** has the site's own limits. The `CrestApps:OutboundRules` section of the host has the lifetime of a permit, the retention of decisions and the topics that are only recorded.

The rules are not legal advice. Until somebody confirmed a review of the rules of a place, nothing automatic sells there.

## Usage

```csharp
var confirmation = await gate.AuthorizeAsync(new OutboundContactRequest
{
    SourceKey = "my-reminders",
    Channel = ConsentChannels.Sms,
    Destination = number,
    AttemptKey = $"my-reminder:{reminder.ItemId}",
});

if (confirmation.IsAllowed)
{
    await dispatcher.SendAsync(message, confirmation.Permit);
}
```

## Extension points

`IOutboundRule`, `IOutboundFactSource`, `ILocationEvidenceSource`, `IOutboundCallerIdSource`, `ISenderRegistrationProvider`, `IReassignedNumberProvider`, `IRelatedNumberSource`, `IOutboundRefusalObserver` and `IOutboundPreviewSource`, all in `CrestApps.OrchardCore.OutboundRules.Abstractions`.

## Documentation

See [Outbound rules](../../CrestApps.Docs/docs/omnichannel/outbound-rules.md) in the technical manual.
