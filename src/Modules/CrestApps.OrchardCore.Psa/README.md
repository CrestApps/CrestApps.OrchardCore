# PSA

Professional services automation for a managed service provider, composed from the CrestApps building blocks. The
module holds no logic another product could need; it adds no admin menu group.

- The **Psa** setup recipe (`Recipes/psa.recipe.json`): a Service Desk desk with an impact and urgency priority matrix,
  Incident, Service Request and Problem ticket types, business hours, Gold, Silver and Bronze service levels, Time
  Tracker stages with Billable and Payable categories, work roles, a default rate card, 14 role templates (service
  administration in PSA Administrator, users and roles in Security Administrator) and the session policy.
- The PSA feature names **Portal Administrator** as the site role of account admins
  (`AccountMembersOptions.AdministratorRoleName`), so Accounts puts every account admin in it and the recipe's
  two-factor role setting reaches them.
- **Settings > PSA** (`ManagePsaSettings`): the **Time Approval** card (the default time approval period, a
  `PayFrequency` kept in `PsaSettings`) and, with Invoicing Billing, the **Billing** card (the default invoice grouping
  of billing review). The Time Tracker stage of a desk's tickets is set on the desk itself.
- **Get Started** (`/Admin/psa/get-started`, not in the menu): a checklist of what to set up, each step an
  `IPsaChecklistStep` that links to its page and says whether its record exists.
- **Migration templates** (`wwwroot/migration/*.csv`): CSV templates for accounts, contacts, assets, agreements, open
  tickets and rate cards, linked from Get Started. Each block owns its ContentTransfer import target; see
  [PSA migration toolkit](../../CrestApps.Docs/docs/modules/psa-migration.md).

## Features

| Feature | Id | Description |
| --- | --- | --- |
| PSA | `CrestApps.OrchardCore.Psa` | PSA settings and the Get Started checklist. Set up a site with the PSA recipe to get the defaults. |

## Documentation

See [PSA](../../CrestApps.Docs/docs/modules/psa.md) in the technical manual.
