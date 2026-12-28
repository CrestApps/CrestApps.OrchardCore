# Agreements

Agreements with accounts, such as support, managed-services, retainer, block-of-hours, per-incident, time and
materials, fixed-price or umbrella contracts: their kind, period, status and versions, what they give, what they cover,
what they bill each period, and how they renew.

- **Kinds and types**: seven kinds registered with `AddAgreementKind`; agreement types (**Content > Agreements >
  Types**) are templates new agreements are made from.
- **Entitlements**: hours, money, incidents or unlimited work per term, month, quarter or year, with rollover (carry,
  capped carry, carried-amount expiry), purchases and automatic top-ups. Balances are computed from the usage every
  `IAgreementUsageProvider` reports, in minutes, money or incidents. A period closes three days after its end and is
  kept as it was (`AgreementClosedPeriod`, with an id that never changes); later changes of the terms don't reach it, and
  removing or replacing an entitlement closes its open period at the change. It lists the entries it counted (for a year
  or so), so each counts once, also when it is split, or deleted and logged again by the same person for the same day;
  other time removed after its period closed stays counted. What is logged late counts in the next period, in the
  renewal's first one, or, for an agreement that ended, in a late adjustment (`AgreementLateAdjustment`).
  Agreements made before entitlements read their
  hours as one Hours entitlement until a resumable step has written and verified it (it compares only the agreements
  it migrated, from their start); an agreement whose entitlements were changed since reads them at once.
  Administrators are notified only when such a step changed agreements or first found differences.
- **Coverage**: include and exclude rules (work roles, stages, subject filters registered with
  `AddCoverageSubjectFilter`, business-hours windows, sites, rate cards); `IAgreementCoverageService` picks the covering
  agreement (most specific first, umbrellas last). Agreements are a Rates scope. The editor picks each criterion by
  name (`AgreementCoverageChoices`) and folds each rule, entitlement, recurring line and milestone behind its own Add
  or Edit button.
- **Currency**: an agreement with recurring lines or any other amount of money names its own currency; one stored without
  it before that rule still opens and saves. Once it has prices, only someone who may view them changes it.
- **Recurring lines** with quantity sources (`AddAdditionQuantitySource`), pro-rata and advance or arrears billing.
  The first and last part periods are billed once: pro-rata lines bill their days (the agreement up to its end, its
  renewal from its start); other lines bill a part period whole, by the renewal when there is one (unless the old
  agreement invoiced it before it was renewed), otherwise by the ending agreement. An arrears line bills its last part
  period on the agreement's last day.
- **Life cycle**: draft, pending signature, active, suspended, expired, cancelled and renewed; renewals with uplift,
  amendments, top-ups, milestones; canceling a renewal that hasn't started turns off the automatic renewal that would make it
  again; observers, workflow events and tasks. The editor shows the status and changes it
  only through the Lifecycle card's moves; **Copy as a Draft** keeps the terms and none of the history or billing.
- **Billing seams**: Agreements bills nothing itself and references no Invoicing or Transactions project. A billing
  feature says what it bills with `AddAgreementBilling` (until then priced top-ups, money amounts and milestones are
  hidden and refused), hears every agreement added, save, status change, renewal, amendment, closed period, late adjustment,
  top-up and billable milestone through `IAgreementObserver` (told after the change is saved, each observer on its own, and again
  when it failed), charges top-ups through `IAgreementTopUpCharger` and adds revenue to the profitability read
  model through `IAgreementProfitabilitySource`; Time Approval and Expenses add the costs through it.
- A portal page, `~/account/agreements`, where the members of an account see its agreements and their balances.
- The `Agreement` record source, so other modules pick an agreement with the `RecordPicker` view component; it offers
  only the agreements of the accounts the user may see.
- A profitability read model, the **Agreements** Data Pipelines source (register, types,
  amendments, entitlement balances and recurring lines), and the `Agreements`,
  `AgreementTypes` and `AgreementAmendments` recipe and deployment steps.

See the [documentation](https://orchardcore.crestapps.com/docs/modules/agreements).
