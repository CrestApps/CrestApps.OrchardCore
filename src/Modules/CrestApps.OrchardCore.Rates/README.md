# Rates

What an hour of work is charged and what it costs.

- **Work roles** (Content > Rates > Work Roles) are the kinds of work people bill as, such as Technician or Project
  Manager. A code is unique among roles; a role in use can't be deleted (modules tell what uses it with
  `AddRateUsage<T>()`), so turn it off instead.
- Permissions: **Manage work roles and rate cards** (`ManageRates`), **View bill rates** (`ViewBillRates`, implied by
  `ManageRates`) and **View cost rates** (`ViewCostRates`, implied by nothing: cost comes from people's pay).
- The **WorkRoles** recipe step and deployment step import and export work roles, matched by id, else by code.
- With Workflows on: the **Work Role Changed** event and the **Set Work Role Active** task. With Audit Trail on, every
  change to a work role is recorded.

See the [documentation](https://orchardcore.crestapps.com/docs/modules/rates).
