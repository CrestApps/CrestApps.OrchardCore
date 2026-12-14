# PSA ASVS 5.0 Level 2 checklists

WP16-T02. One checklist per PSA module, plus one for the platform controls every module shares. Each maps the applicable OWASP ASVS 5.0.0 Level 2 requirements to the test that proves them, by the test's full name.

## How to read a checklist

- **Requirement ids** are ASVS 5.0.0 ids written `v5.0.0-<chapter>.<section>.<requirement>` (for example `v5.0.0-8.2.2`). The text next to each id is a short paraphrase; the standard is authoritative.
- **Level 2** includes every Level 1 requirement. Level 3-only requirements (for example `v5.0.0-1.2.10` CSV injection, `v5.0.0-2.3.5` multi-person approval) are listed only where the module already meets them, marked *(L3, met)*.
- **Status**:
  - **Proven**: the named tests prove it.
  - **Partly proven**: tests prove the main path; what is not proven is listed under *Unproven*.
  - **Platform**: met by the shared controls in [platform.md](platform.md), which has its own proof or plan.
  - **N/A**: the module has no such function (the reason is given).
  - **Unproven**: listed in the checklist's *Unproven* section with a plan.
- **Test names** are full names: `CrestApps.OrchardCore.Tests.*` (unit tests), `CrestApps.OrchardCore.Psa.IntegrationTests.*` (integration tests on a real tenant), `CrestApps.OrchardCore.TenantHierarchy.IntegrationTests.*`. A name that ends in `Tests` names a whole test class.

## Verification

Every test name in this folder and in the threat models was checked with `git grep` when written. `CrestApps.OrchardCore.Tests.Psa.PsaSecurityDocsTests.EveryTestTheSecurityDocumentsName_Exists` keeps it true: it reads every Markdown file under `docs/engineering/psa/security/`, finds each full test name, and fails when the class or the method no longer exists in `tests/`. Rename a test and the build tells you which document to fix.

## Checklists

| Checklist | Modules |
| --- | --- |
| [platform.md](platform.md) | The host and shared building blocks: authentication, sessions, cookies and headers, cryptography, TLS, configuration, logging, attachments, signed links, webhooks, rate limits, the isolation harness |
| [accounts.md](accounts.md) | Accounts, Parties, account members and invitations |
| [tickets.md](tickets.md) | Tickets, e-mail intake, the ticket portal, timeline, knowledge base links |
| [agreements.md](agreements.md) | Agreements and entitlements |
| [rates.md](rates.md) | Rates (work roles, rate cards) |
| [time-and-approvals.md](time-and-approvals.md) | Time Tracker, time approvals, Approvals |
| [projects.md](projects.md) | Projects |
| [resource-planning.md](resource-planning.md) | Resource Planning |
| [expenses.md](expenses.md) | Expenses |
| [invoicing-and-billing.md](invoicing-and-billing.md) | Invoicing, estimates, billing review |
| [accounting-sync.md](accounting-sync.md) | Accounting Sync |
| [inventory-and-procurement.md](inventory-and-procurement.md) | Inventory, purchase requisitions and orders, Assets |
| [integrations.md](integrations.md) | RMM connectors, Data Connectors |
| [ai-suggestions.md](ai-suggestions.md) | AI Suggestions and the PSA AI tools |
| [portal.md](portal.md) | PSA and the PSA portal |
| [users-and-access-review.md](users-and-access-review.md) | Session policy and the Access Review |

## What is not proven, in one place

Each checklist has its own *Unproven* section. The items that matter most across the modules:

| Item | Requirement | Plan |
| --- | --- | --- |
| Agreement and invoice lists are scoped by permission only | `v5.0.0-8.2.2` | Account-scope services and probes (threat-model gap G5) |
| Lifecycle and money events of several modules are not in the Audit Trail | `v5.0.0-16.3.x`, `v5.0.0-16.2.1` | An Audit Trail event provider per module (G6, G7) |
| Security headers (CSP, frame-ancestors, nosniff, Referrer-Policy) and cookie flags are host configuration with no test | `v5.0.0-3.3.x`, `v5.0.0-3.4.x` | An integration test on the PSA tenant's responses; checked again by the penetration test |
| Webhook freshness window | `v5.0.0-9.2.1` (signed message validity period) | Freshness check per provider (G8) |
| Rate limit on the approval decision link and on AI suggestion requests | `v5.0.0-2.4.1` | Rate-limit groups (G9, G13) |
| Inbound e-mail HTML shown to agents | `v5.0.0-1.3.1` | A test that a ticket entry from an HTML e-mail is sanitized on display |
| Expense rules beyond receipts and policy | `v5.0.0-2.2.1`, `v5.0.0-8.2.2` | Expense access-service tests and an isolation probe (G12) |
| Password, MFA and lockout settings are Orchard Core's with no PSA test | `v5.0.0-6.2.x`, `v5.0.0-6.3.1` | Assert the PSA recipe's login settings; the penetration test checks them live |
