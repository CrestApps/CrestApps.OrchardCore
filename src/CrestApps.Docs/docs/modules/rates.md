---
sidebar_label: Rates
sidebar_position: 19
title: Rates
description: Work roles and rate cards, and the resolver that finds what an hour of work is billed and what it costs.
---

| Feature | Feature ID | What it adds |
| --- | --- | --- |
| **Rates** | `CrestApps.OrchardCore.Rates` | Work roles, rate cards, the rate resolver, Rate Preview, the rate cards on staff and account pages, recipe and deployment steps, workflow events and tasks, and the Rates report data source. |
| **Rates API** | `CrestApps.OrchardCore.Rates.Api` | `GET api/rates/v1/resolve`, the resolver over JSON for other systems. |

Rates answers one question for Time Tracker, Tickets, projects and invoicing: what is an hour of this work billed, and what does it cost? Every module that bills time asks the resolver; none keeps an hourly rate of its own.

## Work roles

A work role is the kind of work someone does, such as **Technician** or **Senior Engineer**, with a short unique code (`TECH`). Find them under **Content > Rates > Work roles**. A staff member's editor has a **Rates** card where the default work role of the person is chosen; the resolver uses it when a piece of work names no role. A role that is in use can't be deleted: deactivate it instead.

## Rate cards

A rate card is a dated list of hourly rates in one currency, under **Content > Rates > Rate cards**:

- its **currency**, picked from the currencies Products manages (a text box when Products is off or manages none);
- its scope, chosen in **Applies to**: **Everyone (the default card)**, or a record of a registered scope, listed by the scope's name (an account for the party scope, an agreement, a project); other modules add scopes with `AddRateScope` and an `IRateScopeProvider` (see the `crestapps-rate-scope` skill);
- the dates it is in force (**First day**, **Last day**), and a **Default rate** for work no line matches;
- **lines**, entered on the **Rates** card as a grid of work roles (rows, with **Any role**) by Time Tracker stages (columns, with **Any stage**): each cell is a fixed hourly rate, or, with **×**, a multiplier of the role's rate, such as 1.5 for after-hours work.

The list's row menu has **Activate**, **Retire** and **Copy as draft**.

A card starts as a **Draft**. An **Active** card may not overlap another active card of the same scope and currency. A **Retired** card is kept for the work it priced and can't be made active again; only a draft that nothing used can be deleted. The account page's **Service** tab lists the account's cards, with **Add rate card**.

Rate cards can be imported from a file through [Content Transfer](./content-transfer.md) (target `Rates.RateCard`, one row per line: Card, Currency, Account, EffectiveFrom, EffectiveTo, DefaultRate, WorkRole, Stage, Kind, Rate). Only draft cards are created or changed; a row that can't be applied fails with its reason.

## The resolver

`IRateResolver.ResolveAsync` finds the rate of a piece of work on its local date: a rate set on the work itself wins; otherwise the first card in force that prices it, walking the registered scopes in their order (project, agreement, the account, and any scope a module adds with `AddRateScope<TProvider>(kind, displayName, order)`, whose record the request names in `RateRequest.Scopes`), then the default card. Within a card the line for the work role and stage comes first, then the role's line times the stage's multiplier, then the role's line, then the stage's line, then the card's default rate. The amount is rounded once. A stage without the **Billable** Time Tracker category is not billed. A card in another currency is converted with [Exchange Rates](./exchange-rates.md) on the work's date. When no currency is asked for and a scope has cards in several, `RateRequest.PreferredCurrencies` decides between them, in its order, without converting the rate; with none that matches, the answer is `currency-required`. Time approval prefers the currency of the agreement, then the project's, then the site's (new documents, then Exchange Rates). The answer says which card decided it, so it can be explained.

**Rate preview** (**Content > Rates > Rate preview**) runs the resolver for a day, a role, a stage and an account, and shows the answer. The day starts as today in the user's time zone, and the currency is picked from the managed currencies, or left to the card's own.

## Costs

The cost of a person's hour comes from their pay (Staff Compensation), read in the site's base currency and converted to the bill rate's currency at the work date's rate. It is shown only to those with `ViewCostRates`, wherever it appears: Rate Preview, the API and the Rates report data source (its cost columns are hidden). Bill rates need `ViewBillRates`.

| Permission | Lets a role |
| --- | --- |
| `ManageRates` | Add and change work roles and rate cards, and a staff member's default work role. Implies `ViewBillRates`. |
| `ViewBillRates` | See rate cards, bill rates and Rate Preview. |
| `ViewCostRates` | See what a person's hour costs. |

## API

With **Rates API** enabled, `GET api/rates/v1/resolve?date=2026-12-01&workRole=TECH&stage=AFTERHOURS&account=...&currency=USD` returns the bill rate, the card it came from and, for callers with `ViewCostRates`, the cost. A caller without `ViewBillRates` is refused.

## Recipes, deployment and workflows

The `WorkRoles` and `RateCards` recipe steps create or update records, matched by id, then by code (work roles) or name (rate cards). A rate card line may name its role with `WorkRoleCode` and its stage with `TimeStageCode` instead of their ids:

```json
{
  "name": "RateCards",
  "RateCards": [
    {
      "Name": "Standard rates",
      "Currency": "USD",
      "ScopeKind": "Default",
      "EffectiveFrom": "2026-01-01",
      "DefaultRate": 125,
      "Status": "Active",
      "Lines": [
        { "WorkRoleCode": "TECH", "Kind": "Fixed", "Value": 125 },
        { "TimeStageCode": "AFTERHOURS", "Kind": "Multiplier", "Value": 1.5 }
      ]
    }
  ]
}
```

Deployment plans have matching steps. Workflows get **Work Role Changed** and **Rate Card Changed** events and **Set Work Role Active** and **Set Rate Card Status** tasks.
