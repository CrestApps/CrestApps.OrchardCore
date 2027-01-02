---
name: crestapps-outbound-rules
description: >
  Makes a CrestApps.OrchardCore module call or text people through the Outbound Rules gate, and changes what the gate
  checks: registering an outbound source, purposes, attempt keys, permits and legs, previews, adding a rule, a fact
  source, place evidence or a caller id source, changing a calling rule's data file after a law changed, and running
  the call simulator. Use when adding or touching anything that dials, transfers, texts or broadcasts to a telephone
  number, a telephony or SMS provider, a consent or stop, or a calling rule.
license: Apache-2.0
metadata:
  author: CrestApps Team
  version: "1.0"
---

# CrestApps outbound rules

Nothing reaches a telephone number without a permit, and only `IOutboundRulesGate` makes one. Read
`src/CrestApps.Docs/docs/omnichannel/outbound-rules.md` first; this is the working checklist.

## Call or text from a module

1. Register the way out with `services.AddOutboundSource(key, …)`: display name, channel, technology, default purpose
   and the other purposes it may claim. Depend on the `OutboundRulesConstants.FeatureId` feature.
2. Build an `OutboundContactRequest`. Give everything you know: `Party`, `CampaignId`, `ActorUserId`, `SubjectKind` and
   `SubjectId`. Leave `Purpose` empty when you don't know it; it then counts as marketing.
3. Choose an `AttemptKey` that stays the same when the same attempt is tried again, such as `my-thing:{id}:{number of
   the attempt}`. At most 200 characters. A random key lets a repeated job contact a person twice.
4. `AuthorizeAsync` right before the contact. With planned work, `DecideAsync` when it is planned and `ConfirmAsync`
   right before it leaves.
5. Not allowed: show `IOutboundDecisionDescriber`'s text, keep the work when `NotBeforeUtc` is set, end it otherwise.
6. Allowed: hand the permit (texts) or `confirmation.ToLeg()` (calls) to the provider. Never keep a permit.
7. Do the decision's obligations and report them with `IOutboundObligationReporter`.
8. Add the path to `tests/CrestApps.OrchardCore.Tests/Architecture/outbound-paths.txt` after you reviewed it, and write
   a test that sends through the real entry and reads the stored decision.

A provider takes an `OutboundLeg` and calls `IOutboundLegGuard.UseAsync` before its request, then reports the carrier's
answer with `IOutboundAttemptReporter`. An agent's own device is `OutboundLeg.Internal(endpoint)`.

## Change what is checked

- **A rule** is a pure function: `IOutboundRule` with `this.Pass()`, `this.Refuse(reason)`, `this.Wait(until, reason)`.
  Name the facts it needs in `FactKeys`. No clock, no store, no services.
- **A fact** comes from an `IOutboundFactSource`. Say `Unavailable` when you can't tell. Never turn an exception into
  "nothing found".
- **A law** is a JSON file in `RuleData/{place}`. Give the source with its link and the day you read it, close the old
  version with `effectiveTo` and add a new one. Never edit the values of a version that was in force. A changed rule
  loses its review, on purpose.
- Change `tests/CrestApps.OrchardCore.OutboundRules.Reference` too, from the text of the law and not from the JSON file.
- A new reason code needs a text in `OutboundDecisionDescriber`.

## Check it

```bash
dotnet build tests/CrestApps.OrchardCore.ContactCenter.Simulation -c Release /p:RunAnalyzers=false
sim=tests/CrestApps.OrchardCore.ContactCenter.Simulation/bin/Release/net11.0/CrestApps.OrchardCore.ContactCenter.Simulation
$sim rules --contacts 1000000        # both readings of the laws agree
$sim run --runs 10 --workers 3       # the contact center keeps its promises
```

Tests use real permits: take `TestOutbound.Allowing` or an `OutboundRulesSite`, and `OutboundRulesKit` for rules.
Failures of I1, I2 and I13 never go to a public issue. See `docs/engineering/testing/call-simulator.md`.
