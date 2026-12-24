# Agreement Billing

Bills [Agreements](https://orchardcore.crestapps.com/docs/modules/agreements) through [Invoicing](https://orchardcore.crestapps.com/docs/modules/invoicing): recurring lines on recurring plans, the overage of closed periods, milestones and top-ups, each exactly once. An agreement is collected by hand or charged automatically to its account's default payment method.

Agreements knows nothing of invoices. This module plugs into its seams (observers, the top-up charger, the milestone service and a card on the editor) and into Invoicing's recurring plan source.

With Invoicing Estimates on, an accepted estimate's recurring section can become a draft agreement (`DraftAgreement`). With Invoicing Billing on, billable items can be posted on an invoice per agreement. With Accounting Sync on, prepaid recurring lines and top-ups are released to revenue as they are used.

## Features

| Feature | Feature ID | Purpose |
| --- | --- | --- |
| Agreement Billing | `CrestApps.OrchardCore.Agreements.Invoicing` | Invoices for what agreements owe, a **Billing** card on the agreement editor, **Settings > Agreements > Billing**, and workflow events for missing payment methods and overdue agreements. |

## Dependencies

- Agreements (`CrestApps.OrchardCore.Agreements`).
- Invoicing (`CrestApps.OrchardCore.Invoicing`) and Invoicing Recurring (`CrestApps.OrchardCore.Invoicing.Recurring`).
- Optional: Checkout (`CrestApps.OrchardCore.Checkout`) with a payment provider, to charge automatically.

## Documentation

- [Agreement Billing](https://orchardcore.crestapps.com/docs/modules/agreements-invoicing)
