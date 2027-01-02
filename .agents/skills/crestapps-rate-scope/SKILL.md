---
name: crestapps-rate-scope
description: >
  Skill for letting CrestApps.OrchardCore Rates (CrestApps.OrchardCore.Rates, Abstractions and Core) price work by a
  module's own records: registering a rate card scope with services.AddRateScope<TProvider>(scopeKind, displayName,
  order) in a startup that requires the Rates feature, implementing IRateScopeProvider (SearchAsync for the rate card
  editor's picker, GetDisplayTextAsync for lists), choosing the walk order with RateScopeOrders, naming the work's record
  in RateRequest.Scopes when the module asks IRateResolver for a rate, and keeping records in use with IRateUsage
  (AddRateUsage). Projects and Agreements are the reference scopes. Use this skill whenever the request is to "add rate
  cards per <record>", "price work by <record>", "add a rate card scope" or integrate a module with Rates.
license: Apache-2.0
metadata:
  author: CrestApps Team
  version: "1.0"
---

# Adding a rate card scope

A rate card applies to a **scope**: the default card, an account (the party scope Rates provides), or a record of a
scope another module registers, such as a project or an agreement. `IRateResolver` walks the registered scopes from the
most specific to the least, then the default card, and the first card in force that prices the work decides its rate.
Rates never reads another module's records: the module that owns them registers the scope and a provider that finds and
names them.

## 1. Register the scope

In the module that owns the records, referencing only `CrestApps.OrchardCore.Rates.Abstractions`, in a startup that
requires the Rates feature (Agreements does this):

```csharp
[RequireFeatures(RatesConstants.Features.Rates)]
public sealed class RatesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRateScope<AgreementRateScopeProvider>(
            RatesConstants.ScopeKinds.Agreement,
            LocalizationSource.Create<RatesStartup>("Agreement"),
            RateScopeOrders.Agreement);
    }
}
```

| Argument | |
| --- | --- |
| `scopeKind` | Kept on each card (`RateCard.ScopeKind`); never rename it. Use your record kind, or a constant of `RatesConstants.ScopeKinds` when one exists |
| `displayName` | What the rate card editor and lists call the scope |
| `order` | Where the resolver walks it: lower is more specific. `RateScopeOrders.Project` (100), `Agreement` (200), `Party` (300); a scope registered without one gets `Default` (500), after the party and before the default card. Pick a number between them for a scope that sits between |

## 2. The provider

`IRateScopeProvider` serves one `ScopeKind`:

- `SearchAsync(text, count)` returns `RateScopeChoice(RecordRef scope, string displayText)`s for the editor's picker:
  the first records when `text` is empty, otherwise the ones whose name or number contain it. Query your own index,
  bounded by `count` (clamp it, such as to 50).
- `GetDisplayTextAsync(RecordRef scope)` names one record for lists and the editor; return `null` for another kind or
  a record that doesn't exist.

The `RecordRef` a card keeps in `RateCard.Scope` is the one your provider returned, so use your record kind and id
(`new RecordRef(AgreementsConstants.RecordKind, index.ItemId)`).

## 3. Name the work's record

The resolver only walks a scope the request has a record of. When your module asks for a rate, fill the record of each
scope the work is in: the built-in ones have properties (`Party`, `Agreement`, `Project`), and any other goes in
`RateRequest.Scopes[scopeKind]`:

```csharp
var request = new RateRequest
{
    Date = workDate,
    WorkRoleId = roleId,
    Party = new RecordRef(PartyKinds.Account, accountId),
};

request.Scopes[MyConstants.RateScopeKind] = new RecordRef(MyConstants.RecordKind, record.ItemId);

var resolution = await _rates.ResolveAsync(request, cancellationToken);
```

A module that prices someone else's work (time posting, estimates) can only fill the scopes it knows; a new scope
prices that work only once those callers name its record.

## 4. Keep cards and roles in use

When your records name work roles or rate cards (such as coverage rules), register an `IRateUsage` with
`services.AddRateUsage<T>()`: `GetUsagesAsync(RecordRef record)` returns why a work role
(`RatesConstants.RecordKinds.WorkRole`) or a rate card (`RatesConstants.RecordKinds.RateCard`) can't be deleted, such as
"3 agreement coverage rules".

## Pitfalls

- Never read Rates' stores or cards from your module; ask `IRateResolver`.
- Never round a rate yourself; the resolver rounds the amount once, in the card's currency.
- A scope whose module is turned off leaves its cards in place; they simply aren't walked.
