# Rates

What an hour of work is charged and what it costs.

- **Work roles** (Content > Rates > Work Roles) are the kinds of work people bill as, such as Technician or Project
  Manager. A code is unique among roles; a role in use can't be deleted (modules tell what uses it with
  `AddRateUsage<T>()`; a rate card with a line for the role uses it), so turn it off instead.
- **Rate cards** (Content > Rates > Rate Cards) hold hourly rates in one currency for a period: for everyone (the
  default card), an account (the party scope), or a scope a module adds with `AddRateScope<TProvider>()`, such as an
  agreement or a project. The editor is a grid of work roles by Time Tracker stages: each cell is an hourly rate or a
  multiplier of the role's rate (a multiplier needs a stage), and the default rate prices the rest. A card is a draft,
  then active, then retired; active cards of one scope and currency never overlap in dates. Copy a card to start the
  next one.
- **`IRateResolver`** finds the bill rate of an hour of work: the entry's own rate, else the first card in force on the
  work's local date in the walk of the registered scopes (project, agreement, party, then any scope a module added with
  `AddRateScope`, in its `RateScopeOrders` order; a request names its record of such a scope in `RateRequest.Scopes`),
  then the default card, that prices it (role and stage line, stage
  multiplier, role line, stage line, default rate), converted at Exchange Rates' rate of that date and rounded once. A
  stage outside Time Tracker's Billable category bills zero. The cost of the person's hour comes from Staff
  (`StaffPayRates.CostOn`); strip it with `RateResolution.WithoutCost()` for callers without `ViewCostRates`.
- **Rate Preview** (Content > Rates > Rate Preview, `ViewBillRates`) shows the rate of a role, stage, account and day
  and the card that decided; the cost only with `ViewCostRates`. The **Rates API** feature adds
  `GET api/rates/v1/resolve` with the same rules.
- The staff member's editor has a **Rates** card (for people who manage rates) with the person's default work role;
  work that names no role is priced as it. With Accounts on, an account's page lists its rate cards in the Service tab,
  with **Add Rate Card**. With Content Transfer on, **Rate cards** can be imported from a CSV or Excel file, one row per
  rate (`Card`, `Currency`, `Account`, `EffectiveFrom`, `EffectiveTo`, `DefaultRate`, `WorkRole`, `Stage`, `Kind`,
  `Rate`); an import adds draft cards or changes drafts, never an active card.
- Permissions: **Manage work roles and rate cards** (`ManageRates`), **View bill rates** (`ViewBillRates`, implied by
  `ManageRates`) and **View cost rates** (`ViewCostRates`, implied by nothing: cost comes from people's pay).
- The **WorkRoles** and **RateCards** recipe steps and deployment steps import and export them (a card's line may name
  its role by `WorkRoleCode` and its stage by `TimeStageCode`).
- With Workflows on: the **Work Role Changed** and **Rate Card Changed** events and the **Set Work Role Active** and
  **Set Rate Card Status** tasks. With Audit Trail on, every change is recorded.
- With Data Pipelines on: the **Rates** data source (the rate card register and the work roles). It holds bill rates
  only, never a cost.

See the [documentation](https://orchardcore.crestapps.com/docs/modules/rates).
