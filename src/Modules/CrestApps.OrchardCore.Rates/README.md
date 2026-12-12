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
- Permissions: **Manage work roles and rate cards** (`ManageRates`), **View bill rates** (`ViewBillRates`, implied by
  `ManageRates`) and **View cost rates** (`ViewCostRates`, implied by nothing: cost comes from people's pay).
- The **WorkRoles** and **RateCards** recipe steps and deployment steps import and export them (a card's line may name
  its role by `WorkRoleCode` and its stage by `TimeStageCode`).
- With Workflows on: the **Work Role Changed** and **Rate Card Changed** events and the **Set Work Role Active** and
  **Set Rate Card Status** tasks. With Audit Trail on, every change is recorded.
- With Data Pipelines on: the **Rates** data source (the rate card register and the work roles). It holds bill rates
  only, never a cost.

See the [documentation](https://orchardcore.crestapps.com/docs/modules/rates).
