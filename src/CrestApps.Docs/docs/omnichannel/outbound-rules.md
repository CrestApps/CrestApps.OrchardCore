---
sidebar_label: Outbound Rules
sidebar_position: 2
title: Outbound rules
description: The one check every outbound call and text passes before it leaves, the dated calling rules behind it, and how a module asks it.
user_manual:
  - user-manual/administration/calling-rules
---

| | |
| --- | --- |
| **Feature name** | Outbound Rules |
| **Feature ID** | `CrestApps.OrchardCore.OutboundRules` |

Every call and every text the product sends asks one service first: may this number be contacted, for this purpose, by this path, now? The answer comes from dated rules of the United States, each state and Canada, what the person agreed to or stopped, the do-not-call lists, and the site's own stricter values. It is stored with its evidence, and the carrier adapter only accepts a call or a text that carries it.

The feature is turned on by the features that call or text: Telephony, the Contact Center, Omnichannel, Messaging over SMS, Dispatch's visit notices and the AI agent's texts.

:::warning The rules are not legal advice
Nobody has to take a rule from us. Each one names the law it was read from and the day it was read, and starts as **Not reviewed**. Until a lawyer has confirmed the rules of a place, no machine sells there. See [Reviews](#reviews).
:::

## How a contact is decided

1. The path describes the contact in an `OutboundContactRequest`: the number, the channel, the purpose, how it is dialed (`OutboundTechnology`), the person, the campaign and an attempt key.
2. `IOutboundRulesGate.DecideAsync` collects facts (where the person can be, stops, lists, consents, earlier attempts, the number shown, the site's settings) and evaluates **every** rule, so that the record shows everything that was wrong and not only the first thing.
3. Any refusal refuses. Otherwise the latest "not before" counts. Otherwise the contact is allowed.
4. `ConfirmAsync` asks again right before the call or text leaves, and gives an `OutboundPermit`. It is for one attempt, one number and 30 seconds.
5. The adapter takes an `OutboundLeg` or the permit, and uses it up. Without one there is no way to reach a telephone number: only the gate can make a permit, and an architecture test keeps it so.

A fact that can't be read never counts as good news. The contact waits and is asked about again (`evidence-unavailable`), and when the check itself fails nothing is sent (`gate-unavailable`).

When a number can belong to several places, a contact must be lawful in all of them. A phone number, the addresses of the person and the time zone of the contact are evidence for a place.

## What is checked

| Topic (family) | What it asks | Can be set aside by a person |
| --- | --- | --- |
| Known and reviewed rules (`coverage`) | Is the place known, and are its rules reviewed? | For a call dialed by hand to an unknown place |
| Allowed numbers (`destination`) | Is it a whole number, and not an emergency number? | No |
| Stops (`opt-out`) | Did the person ask to stop? A message that may be a stop holds automatic contacts until somebody read it | No |
| Do-not-call lists (`registry`) | Is the number on your own list, or on a national or state list, and is the copy recent enough? | No |
| Hours (`hours`) | Is it an hour the law and the site allow, on the person's clock, also on Sundays and holidays? | Yes |
| Consent (`consent`) | Is there a consent of the right kind for this seller, channel, purpose and technology? | No |
| How often (`frequency`), Campaign attempts (`campaign`) | How often was the number contacted lately? | Yes |
| Abandoned calls (`abandonment`) | Is the campaign under the share the law allows? | No |
| Number shown (`caller-id`) | Is the number yours, and can it be called back? | No |
| Registration for texts (`registration`) | Are the brand and campaign of a long code registered? | No |
| Numbers with a new owner (`reassigned-number`) | Was the number given up since the person agreed? | No |
| Requested callbacks (`requested-callback`) | Did the person ask for it, for this number, and lately? | No |
| Artificial voice, Recording, What a text says (`voice`, `recording`, `message-content`) | What has to be said? These give duties, such as "say that the voice is artificial" | No |

What a rule requires comes back as an **obligation** of the decision. The path that has to do something reports it with `IOutboundObligationReporter`, and the decision then shows it as done or missed.

## Purposes

The purpose decides most of it. A path that doesn't know why it contacts somebody says nothing, and that counts as marketing.

| Purpose | For |
| --- | --- |
| `Marketing` | Selling, also in part |
| `Informational` | News the person didn't ask for and that sells nothing |
| `Transactional` | About something the person bought, booked or owes |
| `RequestedCallback` | The person asked to be called back |
| `ConversationReply` | An answer to a message of the person |
| `SecurityCode` | A code to sign in |
| `ServiceTransfer` | Connecting somebody who is already on the line |
| `ComplianceReply` | The confirmation of a stop, or the answer to HELP |

Campaigns, broadcasts and the **Send SMS** workflow tasks have the field **What the calls and texts are for**. Whoever states another purpose than marketing is recorded with the claim.

## The rules

The rules are JSON files inside the module, one file per topic and place, each with its legal source, the day it was read, the dates it is in force and the questions left for a lawyer. 33 places have rules of their own; the other states use the federal ones. A place nobody has researched refuses automatic marketing.

A rule changes with a release. Nothing is downloaded and nothing can be edited in the admin, so that nobody loosens the law by accident. A site can only be stricter.

### Reviews

Each rule has a review state.

| State | What it does to automatic calls and texts that sell | What it does to a call dialed by hand |
| --- | --- | --- |
| Not reviewed | Refused | The rule is enforced |
| Reviewed | The rule is enforced | The rule is enforced |
| Review is due | Refused | The last known rule is enforced |

Somebody with **Manage the rules for outbound calls and texts** prints the rules of a place, gives them to a lawyer and then confirms the review with the lawyer's name, a reference and the day it counts until. When a release changes a rule, its review ends. The dashboard of the admin warns 30 days before a review is due.

## Settings

**Settings** → **Outbound rules** (permission `ManageOutboundRules`).

| Setting | What it does |
| --- | --- |
| Calling hours | A [business hours](../user-manual/business-hours.md) schedule that makes the hours of the law shorter |
| Use the hours on the person's clock | Otherwise the schedule counts in its own time zone |
| Most contacts to one number, counted over | The site's own limit, such as 3 in 24 hours |
| Most abandoned calls | The share at which the dialer stops, below the one of the law |
| A callback request counts for | After these days a request no longer counts |
| A do not call registry copy counts for | How old a downloaded copy may be |
| A stop by text also ends calls | Makes each stop count for every channel |
| Other numbers that may be shown | Numbers at another carrier that are yours |
| Calls and texts by a person: what they are for | The purpose of a call or text an agent makes on their own |

They are in the `OutboundRulesSettings` site settings, and recipes and deployment plans carry them.

### Configuration

The `CrestApps:OutboundRules` section of the host or a tenant:

| Key | Default | What it does |
| --- | --- | --- |
| `PermitSeconds` | `30` | How long a permit can be used (5 to 120) |
| `RetryMinutes` | `10` | How long a contact waits when a fact couldn't be read |
| `RecordOnlyFamilies` | empty | Topics that only write down what they would refuse. For moving a busy site over step by step. Stops, do-not-call lists and destinations always refuse |
| `RetentionDays` | `1827` | How long decisions are kept as evidence, at least `731` |

:::caution
`RecordOnlyFamilies` turns a part of the law off. Use it for days and not for months, and read the decisions it leaves behind: they say "would have been refused".
:::

## Permissions

| Permission | Allows |
| --- | --- |
| Manage the rules for outbound calls and texts (`ManageOutboundRules`) | The settings and the reviews |
| View the decisions about outbound calls and texts (`ViewOutboundDecisions`) | The rules, the decisions, checking a number or a campaign, and the reports. Managers of the rules have it |
| Override a refused outbound call (`OverrideOutboundRules`) | Setting a refusal of one's own hand-dialed call aside, once and with a reason. Security critical |

## Decisions and reports

Each decision is an `OutboundDecisionRecord`: what was asked, every rule's answer, the facts behind it, the version of the rules, what the carrier answered and what was said in the call. They are kept for five years, without the number once the person's data is erased. [Reports](../contact-center/report-catalog.md) have a data source for decisions and one for refusals that were set aside.

Two [AI tools](../ai/tools.md#calling-rules-tools) read them: `checkCallingRules` and `listOutboundDecisions`.

## For developers

### Ask before you call or text

Register the path, so that it has a name and a purpose it may claim:

```csharp
services.AddOutboundSource("my-reminders", source =>
{
    source.DisplayName = LocalizationSource.Create<Startup>("Reminder");
    source.Channel = ConsentChannels.Sms;
    source.Technology = OutboundTechnology.AutomatedDialing;
    source.DefaultPurpose = ConsentPurposes.Transactional;
});
```

Then ask, and send with what you get:

```csharp
var confirmation = await gate.AuthorizeAsync(new OutboundContactRequest
{
    SourceKey = "my-reminders",
    Channel = ConsentChannels.Sms,
    Destination = number,
    AttemptKey = $"my-reminder:{reminder.ItemId}",
}, cancellationToken: cancellationToken);

if (!confirmation.IsAllowed)
{
    // confirmation.Decision says why, and when it can be tried again.
    return;
}

await dispatcher.SendAsync(message, confirmation.Permit, cancellationToken);
```

- `AuthorizeAsync` decides and confirms in one step. Use `DecideAsync` when the work is planned earlier than it is done, and `ConfirmAsync` right before it leaves.
- The attempt key is the same when the same attempt is tried again. One attempt is one decision and one permit, so a repeated job can't contact a person twice.
- `PreviewAsync` answers without writing anything down.
- A leg to an agent's own phone or to an extension needs no permit: `OutboundLeg.Internal(endpoint)`. It refuses anything that is a telephone number.
- Orchard Core's `ISmsService`, `ISmsProvider` and the SMS notifications ask too, through a guard around every provider. Say what a text is for with `OutboundPurposeScope.Begin(ConsentPurposes.Transactional)`.

### Extend it

| To add | Implement | Register with |
| --- | --- | --- |
| A rule | `IOutboundRule`, a pure function of the facts | `AddOutboundRule<T>()` |
| A fact | `IOutboundFactSource` | `AddOutboundFactSource<T>()` |
| Evidence of where a person is | `ILocationEvidenceSource` | `AddLocationEvidenceSource<T>()` |
| Numbers that are yours | `IOutboundCallerIdSource` | `AddOutboundCallerIdSource<T>()` |
| The registration of a sender | `ISenderRegistrationProvider` | `AddSenderRegistrationProvider<T>()` |
| A lookup for given-up numbers | `IReassignedNumberProvider` | `AddReassignedNumberProvider<T>()` |
| The records of a number the person also has | `IRelatedNumberSource` | `AddRelatedNumberSource<T>()` |
| Something that reacts to a refusal | `IOutboundRefusalObserver` | `AddOutboundRefusalObserver<T>()` |
| Contacts that can be checked before they are contacted | `IOutboundPreviewSource` | `AddOutboundPreviewSource<T>()` |

A rule never reads anything itself, which is what makes an old decision repeatable. A rule or a source that throws makes the contact wait.

### Tests

- `tests/CrestApps.OrchardCore.Tests/OutboundRules`: each rule as a table of place, time, consent and outcome.
- `OutboundPathInventoryTests` and `OutboundPermitArchitectureTests`: every path in the compiled product that reaches a carrier is on a reviewed list and takes a permit.
- `tests/CrestApps.OrchardCore.OutboundRules.Reference`: a second reading of the laws that shares no code with the first. The [call simulator](https://github.com/CrestApps/CrestApps.OrchardCore/blob/main/docs/engineering/testing/call-simulator.md) compares the two on random contacts.
