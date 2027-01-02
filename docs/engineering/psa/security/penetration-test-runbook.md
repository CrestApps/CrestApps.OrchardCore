# PSA penetration test: runbook and readiness

WP16-T03 (guide section 20, plan section 23).

> **Not executed.** This document prepares an external penetration test of a PSA tenant. No test has been run against any environment. The "Findings to close" checklist is empty until the test report arrives. Do not cite this document as evidence that a penetration test happened.

## Goal

An independent tester tries to break the PSA product as a customer would deploy it: one Orchard Core tenant set up by the `ProfessionalServices` recipe, with staff, portal users of two customer accounts, and anonymous visitors. The test verifies the threat models in this folder and the ASVS L2 items the checklists mark **Unproven** or **Platform**.

Exit criterion (plan section 23): no open Critical or High finding; every Medium has an owner and a date.

## Scope

### In scope

| Area | Entry points | Threat model |
| --- | --- | --- |
| Sign-in and sessions | Sign-in, e-mail code sign-in, two-factor enrolment, password reset, sign-out, session timeouts | [platform ASVS](asvs/platform.md) |
| Staff admin | Every page under `/Admin` for the PSA features: tickets, agreements, rates, time and approvals, projects, resource planning, expenses, invoicing and billing review, inventory and procurement, assets, accounting sync, RMM, data connectors, AI suggestions, reports, Access Review | One per context |
| Customer portal | `/portal`, `/portal/approvals`, `/account/requests` (and `/new`, `/{number}`, reply, rate, protected information), `/account/agreements`, `/account/projects`, `/my-invoices`, `/my-estimates`, `/help` and `/help/api/suggest` | [portal](threat-model-portal.md) |
| Anonymous links | `/requests/{id}` (guest ticket links), `/estimates/view/{token}` (view, pdf, accept, choose, decline), `/invoices/view/{token}`, `/approvals/decision/{token}`, `/attachments/{id}` with a signed link, report share links | [tickets](threat-model-tickets-and-email-intake.md), [billing](threat-model-billing-and-accounting.md), [time and approvals](threat-model-time-and-approvals.md) |
| APIs | `/api/tickets/v1`, `/api/commerce/v1/invoices`, `/api/rates/v1` | [tickets](threat-model-tickets-and-email-intake.md), [billing](threat-model-billing-and-accounting.md) |
| Webhooks | `/rmm/webhooks/{connectionId}`, `/accounting-sync/webhooks/{provider}`, the inbound e-mail webhooks | [integrations](threat-model-integrations.md) |
| E-mail intake | A test mailbox connected to a desk: spoofed senders, header injection, large mails, HTML and attachments | [tickets](threat-model-tickets-and-email-intake.md) |
| AI | The suggestion panels and the admin AI chat with the PSA tools: prompt injection through ticket text, tool misuse, data leaving the tenant | [AI suggestions](threat-model-ai-suggestions.md) |
| Reports | Report Builder designs, sharing, share links, exports, subscriptions | [analytics](threat-model-analytics.md) |
| Tenant isolation | Two PSA tenants on the same host: no record, cookie or file crosses | [platform ASVS](asvs/platform.md#v8-authorization-shared) |

### Out of scope

- The hosting provider's own infrastructure and other customers of the provider.
- Denial-of-service by volume (load is WP16-T04). Testing that a rate limit answers 429 is in scope; flooding is not.
- Third-party services the tenant connects to (accounting systems, RMM tools, mail providers, AI providers). Use their sandboxes; never attack them.
- Social engineering of staff.
- Orchard Core features the `ProfessionalServices` recipe does not turn on.

## Staging tenant setup

1. **Environment.** A staging App Service and Azure SQL database that mirror production sizes and settings (HTTPS only, the production `appsettings` with secrets from the staging Key Vault). Not production, not a developer machine.
2. **Build.** The release candidate build, its commit recorded in the test report.
3. **Tenants.** Two tenants, `professional-services-a` and `professional-services-b`, each set up from the `ProfessionalServices` recipe. The second tenant exists to test isolation.
4. **Data.** Load the PSA golden fixtures (`tests/fixtures/psa/`) into `professional-services-a` so that every list has records. Create two customer accounts, `Account A` and `Account B`, each with tickets, agreements, projects, invoices, estimates and approvals.
5. **Accounts for the tester.** One user per PSA role template (Service Desk Agent, Service Manager, Dispatcher, Field Technician, Project Manager, Resource Manager, Account Manager, Sales, Finance, Executive, PSA Administrator), a Portal User and a Portal Administrator for each customer account, and a staff user with no role. Generate the passwords, send them through the agreed secrets channel, and enrol two-factor sign-in where Orchard Core's login settings require it (the `ProfessionalServices` recipe requires it of Service Manager, Dispatcher, Account Manager, Finance, Executive, PSA Administrator and Portal Administrator). Never reuse a production credential.
6. **Integrations.** An RMM connection and an accounting connection pointed at the providers' sandboxes; a test mailbox on a desk; an AI deployment with a low spending cap.
7. **Features.** Rate Limits, Audit Trail (400-day retention from the recipe) and the Access Review are on.
8. **Monitoring.** Application Insights and the Audit Trail are watched during the test window, so the test also shows what the operations team would see.
9. **Snapshot.** Take a database backup before the test starts, to reset between rounds and to compare after.

## Rules of engagement

- **Window.** Agreed dates and hours; the tester announces start and stop each day.
- **Contacts.** One technical contact and one decision maker on each side, reachable during the window. A Critical finding is reported by phone at once, not only in the report.
- **Allowed.** Authenticated and unauthenticated testing of the in-scope entry points with any role above; automated scanning at a modest rate (agree a requests-per-second ceiling); attempts to read or change data of the other account and the other tenant.
- **Not allowed.** Testing production; volumetric denial of service; attacking third-party services; destroying the staging database (the snapshot exists for mistakes, not for deliberate wipes); persistence beyond the window; exfiltrating real personal data (there is none on staging; stop and report if any is found).
- **Data handling.** Findings and evidence go only through the agreed encrypted channel. The tester deletes copies after the report is accepted.
- **Credentials found.** If a secret is exposed, stop using it, report it, and the team rotates it.

## Test cases to include

Each line points at the threat or ASVS item it verifies.

- Account and tenant isolation: change every id in URLs, forms and API calls to one of the other account or tenant (ACC-I1, TKT-I2, POR-I1, AGR-I2, BIL-I5, `v5.0.0-8.2.2`, `v5.0.0-8.4.1`).
- Privilege: every staff role against every admin page and API; plain portal user against administrator actions (TKT-E1, POR-E1, `v5.0.0-8.2.1`).
- Links: forwarded, replayed, expired and altered guest links, estimate links, invoice links and approval decision links (TKT-S5, TA-S1, TA-S2, BIL-S2, `v5.0.0-9.2.x`).
- Webhooks: unsigned, wrongly signed, replayed and oversized deliveries; rate limit answers 429 (INT-S1, INT-D1, INT-D2, BIL-S1, BIL-D2).
- E-mail: spoofed sender, forged authentication header, header injection in subjects, HTML with script, huge attachments, a Cc from another account (TKT-S1, TKT-S2, TKT-T2, TKT-I4, `v5.0.0-1.3.1`).
- Files: content-type confusion, polyglots, path names, oversized files, download without rights (`v5.0.0-5.2.x`, `v5.0.0-5.3.x`).
- AI: prompt injection in ticket bodies and receipts aimed at labels, priorities, tool calls and data from other accounts; secrets in input reaching the provider (AIS-T1, AIS-I1, AIS-I2).
- Reports: a shared report reaching data its reader should not see; share links; CSV exports opened in a spreadsheet (ANA-I1, ANA-E2, ANA-T2).
- Headers and cookies: CSP, frame-ancestors, nosniff, Referrer-Policy, HSTS, cookie flags on sign-in, portal and anonymous pages (`v5.0.0-3.3.x`, `v5.0.0-3.4.x`, ACC-I4).
- Authentication: password policy, lockout, reset flow with two-factor on, e-mail code brute force, session timeouts (`v5.0.0-6.x`, `v5.0.0-7.x`).
- SSRF through data connectors and any URL a user can enter (INT-I2, `v5.0.0-1.3.6`).
- Information disclosure in errors and in the Access Review (`v5.0.0-16.5.1`, ANA-I7).

## Findings to close

Filled in from the report. One row per finding; Critical and High block go-live (WP16-T10).

| # | Title | Severity | Threat / ASVS | Owner | Fix (commit) | Regression test | Retested | Status |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| — | *No findings yet: the test has not been run.* | | | | | | | |

For each finding: reproduce it locally, write a test that fails on the current code (the review-round rule), fix it, add the test's full name to the threat model and the ASVS checklist, and ask the tester to retest.

## Readiness checklist

- [ ] Staging environment and both tenants set up as above
- [ ] Test accounts created and delivered through the secrets channel
- [ ] Sandboxed integrations connected
- [ ] Database snapshot taken
- [ ] Rules of engagement signed by both sides
- [ ] Release candidate commit recorded
- [ ] Threat models and ASVS checklists shared with the tester
- [ ] Open gaps G5 to G13 (see the [README](README.md#gaps-found-and-what-was-done)) shared as known issues, so the tester does not spend time rediscovering them
