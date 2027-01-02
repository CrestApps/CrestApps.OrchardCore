# Professional Services

Professional services automation for a managed service provider, composed from the CrestApps building blocks. The
module holds no logic another product could need; it adds no admin menu group.

- The **ProfessionalServices** setup recipe (`Recipes/professional-services.recipe.json`): a Service Desk desk with an impact and urgency priority matrix,
  Incident, Service Request and Problem ticket types, business hours, Gold, Silver and Bronze service levels, Time
  Tracker stages with Billable and Payable categories, work roles, a default rate card, 14 role templates (service
  administration in Professional Services Administrator, users and roles in Security Administrator) and the session policy.
- The Professional Services feature names **Portal Administrator** as the site role of account admins
  (`AccountMembersOptions.AdministratorRoleName`), so Accounts puts every account admin in it and the recipe's
  two-factor role setting reaches them.
- **Settings > Professional services** (`ManageProfessionalServicesSettings`): the **Time Approval** card (the default time approval period, a
  `PayFrequency` kept in `ProfessionalServicesSettings`) and, with Invoicing Billing, the **Billing** card (the default invoice grouping
  of billing review). The Time Tracker stage of a desk's tickets is set on the desk itself.
- **Get Started** (`/Admin/professional-services/get-started`, not in the menu): a checklist of what to set up, each step an
  `IProfessionalServicesChecklistStep` that links to its page and says whether its record exists.
- **Migration templates** (`wwwroot/migration/*.csv`): CSV templates for accounts, contacts, assets, agreements, open
  tickets and rate cards, linked from Get Started. Each block owns its ContentTransfer import target; see
  [Professional services migration toolkit](../../CrestApps.Docs/docs/modules/professional-services-migration.md).

## Features

| Feature | Id | Description |
| --- | --- | --- |
| Professional Services | `CrestApps.OrchardCore.ProfessionalServices` | Professional services settings and the Get Started checklist. Set up a site with the Professional Services recipe to get the defaults. |

## Documentation

See [Professional Services](../../CrestApps.Docs/docs/modules/professional-services.md) in the technical manual.
