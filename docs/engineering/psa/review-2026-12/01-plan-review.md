# 1. Review of the plan against the industry

Reviewed: `docs/engineering/psa/psa-platform-plan.md` as it stands on `ma/professional-services-platform-implementation-6c7235` (commit `d4cbe9879`), which is newer than the copy in pull request #1378.

Following `AGENTS.md` and decision D-28, this page names no product. "The leading products" are the most used PSA products for managed service providers (MSPs); "project-services products" are the PSA products that consulting, engineering and agency firms use. Published standards are named and linked.

## 1.1 Verdict

**The plan is industry-standard for the ticket-to-invoice spine of the leading MSP products. It is ahead in places, behind in three, and its two-factor and password rules are below current guidance.**

A second, independent review checked this page (chapter 4): it confirmed 18 findings, corrected 13 and refuted one (P-27). A finding marked ◆ is corrected in section 4.3, and the ten findings it added (PN-1 to PN-10) are in section 4.4.

| | |
| --- | --- |
| **Matches the leaders** | The six contract models, covered and excluded roles and work types, rate = work role × work type, recurring billing with quantity sources, approve-and-post, service levels in business hours, change management with a change advisory board, e-mail intake, procurement, the client portal |
| **Ahead of the leaders** | Critical-path scheduling with baselines in the base product (against MSP products; project-services products were not compared). Three internal strengths that public product documents can neither confirm nor deny for others: per-customer isolation tested by a harness, money paths idempotent by key, AI answers scoped to what the caller may read |
| **Behind the leaders** | Supervised autonomous AI in the service desk; the companion capabilities every MSP buys next to its PSA (licence reconciliation, co-managed IT, documentation and credentials, business reviews, chat intake); the finance of project-based services (revenue schedules, forecasting) |
| **Below current guidance** | Two-factor sign-in is required of selected roles only; password rules are below NIST SP 800-63B-4. The session limits are stricter than that standard; only their citation is old |

## 1.2 Where the baseline (sections 2 and 3) needs correcting

| # | Finding | Evidence | Change to the plan |
| --- | --- | --- | --- |
| P-01 | **The research covered MSP products only.** Projects (M11) and Resource Planning (M12) were not compared with any project-services product, where revenue recognition, revenue forecasting and utilization targets are core | Section 2 "Research limits" names "the three leading PSA products for IT service providers" | Add a project-services baseline to section 2 and trace M11 and M12 against it |
| P-02 ◆ | **The AI baseline stops short of unattended agents.** The plan has agent protocols both ways and an agentic operations row, but nothing on approving, overseeing and marking the work an agent does without a person. By 2026 the leading products ship protocol servers and triage agents; full intake-to-resolution agents are mostly announced or in early access | Sections 2.1, 20 and 21 | Add that gap to the AI rows of sections 2, 3 and 20; see P-13 |
| P-03 | **Co-managed IT is missing**, though one of the three products the plan reviewed has had it for years: the customer's own IT staff work their account's tickets as restricted agents | No mention in sections 2, 3 or 21 | Add it as a capability row; see P-11 |
| P-04 ◆ | **Prevalence figures disagree.** Section 21 shows ticket templates as 1 of 3, but at least three products have them (section 3 has no templates row). Section 3 and section 21 give different figures for the knowledge base (3/3 and 2/3) and for opportunities (3/3 and 2/3) | Sections 3 and 21 | Correct the two mismatches and the templates figure of section 21 |
| P-05 ◆ | **Standards have moved.** ITIL (Version 5) was published in February 2026 with guidance on governing AI; PMBOK 8 (November 2025) has seven performance domains, including risk and finance. The plan names ITIL without an edition in section 2.1 and cites ITIL 4 and EIA-748 only in its appendix. ITIL 4 still runs beside version 5, and EIA-748 has a revision E (February 2026) | Section 2.1 and the appendix | Cite ITIL 4 with ITIL (Version 5), and EIA-748E; add a project risk and issue log to M11 (P-19) |
| P-06 ◆ | **WCAG is not named in the plan.** The implementation does target WCAG 2.2 AA (`docs/engineering/psa/accessibility.md`, `ProfessionalServicesAccessibilityTests`), which is ISO/IEC 40500:2025 | Section 22 says "accessibility audit". The accessibility page is a scripted subset and lists manual checks that were not done | Name WCAG 2.2 AA as the target in section 23 and keep the manual checks as open work |

## 1.3 Security baselines to update

| # | Finding | Evidence | Recommendation |
| --- | --- | --- | --- |
| P-07 ◆ | **Two-factor sign-in is required of ten roles, not of every staff user.** Service Desk Agent, Field Technician and Sales are exempt. The agent sees its teams' tickets and the technician assigned ones; the agent and Sales can read every account and contact; a custom staff role is exempt too. The leading practice is two-factor (or single sign-on) for every user with no opt-out, and CISA's advisory for MSPs asks for it on every account that reaches customer environments ([AA22-131A](https://www.cisa.gov/ncas/alerts/aa22-131a)) | D-20; `src/Modules/CrestApps.OrchardCore.ProfessionalServices/Recipes/professional-services.recipe.json` lines 160 to 172 and 530 to 595 | List every staff role and the `Staff` role in `RoleLoginSettings` in the PSA recipe. Keep Portal User optional. This changes D-20, so it is a decision for the maintainer (OD-12) |
| P-08 ◆ | **The session limits cite a superseded revision, and are stricter than the current one.** D-20 cites NIST SP 800-63B and sets 30 minutes idle and 12 hours overall, the revision 3 figures. [Revision 4](https://pages.nist.gov/800-63-4/sp800-63b/aal/) (2025) says an AAL2 session should end after at most 1 hour idle and 24 hours overall, and that a phishing-resistant sign-in must be offered | D-20; `professional-services.recipe.json` lines 152 to 158 | Keep 30 minutes and 12 hours as the stricter house default, cite revision 4, and have the recipe turn on Orchard Core's passkeys so a phishing-resistant option is offered |
| P-09 | **Leavers and network limits are not covered.** Section 16.5 lists the evidence a SOC 2 or ISO 27001 audit asks for, but not automatic de-provisioning (SCIM) or sign-in limited to known networks | Section 16.5 | Record both as known gaps in section 16.5; no code now |

## 1.4 Capabilities the leading products have that the plan lacks

Each row was checked in the code as well as in the plan. "Home" follows the reuse ladder: an existing building block where one owns the concept, a new small block only where none does, and the `ProfessionalServices*` modules only for composition.

| # | Capability | How common | Plan and code today | Home (reuse ladder step) | Priority |
| --- | --- | --- | --- | --- | --- |
| P-10 ◆ | **Per-entry billing override**: billable, no charge (shown at zero on the invoice) or do not bill, with a reason | Most products in both segments | D-11 forbids it. A reviewer can mark a billable item non-billable in Billing Review, but covered time never becomes a billable item, so "no charge, shown on the invoice" can't be expressed | Time Tracker: an audited, permissioned override on the entry; the stage stays the default (step 3, extension point on the owner) | High |
| P-11 | **Co-managed IT**: the customer's IT staff as restricted agents on their own account's tickets | Some MSP products, growing | Absent. No code | Accounts: an "account agent" member role; Tickets: a scope "my account's tickets" in `ITicketAccessService`; a role template in the `ProfessionalServices` recipe (step 2 and 3) | High |
| P-12 | **Moving a charge before it is posted**: the agreement on a time entry can be changed until the entry is approved and posted, then it is locked | Leading practice | "Time is charged to an agreement when it is logged and never moved" (section 5.3). Only reversals exist | Time Tracker: an audited "reassign charge" command for entries not yet posted; show pending and approved usage separately (step 3) | High |
| P-13 ◆ | **Supervised autonomy for AI**: a tier per tool (suggest, act after approval, act alone), an oversight report, and "created by agent" on the record | Most leading MSP products in 2026 | D-10: drafts only, auto-apply for triage only. A per-call tool approval exists, and a suggestion records that it was applied automatically. Missing: approval for unattended runs, a mark on the changed record, an oversight report | AI suite: extend the existing tool approval with an Approvals queue for unattended runs, and mark the record through Timeline (step 3). No second tier model, no PSA code | Medium |
| P-14 | **Licence and consumption reconciliation**: quantities of cloud subscriptions synced from the vendor and compared with what the agreement bills | Most MSP products, natively or through a companion | Quantity sources exist for contacts, assets and RMM devices (`IAdditionQuantitySource`) | A small integration block that registers one more quantity source, and a variance data set in Agreement Billing (step 2) | Medium |
| P-15 | **Revenue schedules**: recognized, billed and deferred revenue per period for fixed-price and prepaid work | Most project-services products; few MSP products | D-09 keeps recognition in the accounting package. Only prepaid usage is exported (`IPrepaidRevenueSource`); fixed-price progress is not | Keep D-09 (no general ledger). Add a schedule per agreement or project and export it through Accounting Sync (step 3) | Medium |
| P-16 ◆ | **Revenue and margin forecast** from backlog and the weighted pipeline; the pipeline as soft demand in resource planning | Most project-services products | A weighted pipeline report and a recurring-charge forecast exist on `main`; there is no combined forecast, and the pipeline is not a work item source | Join the two in one forecast data set; take soft demand from estimate labor lines, which carry a work role (step 2) | Medium |
| P-17 | **Covered time in the billing review**: every billable item passes finance, covered ones as zero-value lines | Leading practice for approve-and-post | Only uncovered or overage time becomes a billable item (M13, M17) | Invoicing Billing: covered items as zero-value review lines (step 3) | Medium |
| P-18 | **Chat intake** from the collaboration tools customers already use | Some MSP products (companion) | Absent | A channel provider in Omnichannel Messaging and a Tickets bridge shaped like `Tickets.Email` (step 2) | Low |
| P-19 | **Project risk and issue log; earned value by method** (percent of effort overstates fixed-price progress) | PMBOK 8 risk domain | Absent; earned value from effort only | Projects (step 3) | Low |
| P-20 ◆ | **A cap on time and materials** (not to exceed) and a **rate for one person** | Common contract wording | Absent; rates are keyed by role and stage | A cap on the agreement's billing terms or the project budget, applied at posting (past a cap nothing is billed, so it is not an entitlement); Rates: an optional staff member on a rate line (step 3) | Low |
| P-21 ◆ | **A customer-facing AI assistant** that gathers details and resolves or files the request | Some MSP products | Section 20 covers technician-facing AI only | An AI chat profile on the portal with new portal-safe ticket and knowledge tools scoped by party (the staff tools need staff permissions); the assistant says it is AI (step 3) | Low |
| P-22 | **Documentation and a credential vault** linked to accounts, assets and tickets | Most MSP products (companion) | Absent | Knowledge Base articles with an account audience, and a small block for stored credentials on `ISensitiveValueProtector` (step 4) | Low |
| P-23 | **Business reviews**: a roadmap, asset life cycle and costed recommendations per account | Some MSP products (companion) | Account health score and a monthly service report only | Accounts: a review record whose recommendations become opportunities; a report template (step 3) | Low |
| P-24 ◆ | **Distributor catalog**: live price and stock, electronic orders | Most MSP products (companion) | Deferred (T25); supplier price lists are built | Inventory: a catalog source together with the purchase order transmitter the plan names, which is not built (step 3) | Low |
| P-25 | **Automatic payment of recurring agreements** | Most MSP products through add-ons | Built on `main` (`AgreementCollectionMode`, saved payment methods), not set up by the PSA recipe or offered on the portal | `ProfessionalServices` recipe and the portal's agreement page (step 1) | Low |

Not a gap after checking the code: **closed periods and late adjustments for agreement balances**. The plan (D-06) still says balances are only computed, but `AgreementClosedPeriod` and `AgreementLateAdjustment` exist in `Agreements.Abstractions` and are what Agreement Billing bills from. Only the text of D-06 is stale.

## 1.5 Decisions that differ from common practice

| Decision | What the leading products do | Verdict | Recommendation |
| --- | --- | --- | --- |
| **D-09** Revenue recognition stays in the accounting package | MSP products do the same. Project-services products compute a schedule and give finance a figure to confirm | Defensible for MSPs; a gap for the firms Projects is built for | Keep it; add the export of P-15 |
| **D-10** AI drafts by default, auto-apply for triage only | Supervised autonomous actions with oversight | Right as the default tier, wrong as the ceiling | P-13 |
| **D-11** Billable is decided by the stage only | The work type sets the default and each entry keeps a switch | Too strict: goodwill on one entry means moving it to another stage, which changes its rate and its work-type reports | P-10 |
| **D-06** Balances are computed from usage | Purchases, periods and adjustments are stored | Already met by the code (closed periods and late adjustments) | Update the text of D-06 and section 9.2 |
| **D-05** One tenant per provider, customers isolated by scope | The same | Matches. Two strains: co-managed agents (P-11) and providers with several legal entities, whom "one tenant per legal entity" splits | Keep it; add P-11 and record the multi-entity limit as a known gap |
| **D-12** Billing waits for the person's period approval | Timesheet approval is optional in at least one leading product; a desk can post on ticket close | Defensible; slower cash for break-fix desks | Allow a desk to post a ticket's time when the ticket is solved, as a setting |
| **D-20** Sessions, two-factor sign-in and passwords | Two-factor for every user | Sessions are stricter than the standard; two-factor coverage and password rules are below it | P-07, P-08, PN-1 (OD-12) |
| **D-24, D-27** No native app | The leading products ship native apps | Defensible because the offline Field page exists | Write acceptance criteria for the installable web app now: web push for assignment, service-level warnings and approvals; offline time entry; the camera for receipts and serial numbers |

## 1.6 The plan no longer describes what was built

These are differences between the plan and the code on the branch. Each is either a change to make in the code (chapter 2) or a line to correct in the plan.

| # | The plan says | The code has | Action |
| --- | --- | --- | --- |
| P-26 | "Three thin modules" (section 1); `ProfessionalServices.Analytics` composes cross-module KPIs | `ProfessionalServices.Analytics` is 5,697 lines of C#: a KPI calculator for single-owner KPIs, an insight engine, a snapshot store and a dashboard widget | Finding E-01 and E-02 |
| P-27 | *Withdrawn by the second review.* The plan says Templates and Recurring are optional features of the Tickets module and escalation sits inside existing features (M07) | The code does exactly that | None. Finding C-07 stands as a design point |
| P-28 | "Admin CRUD uses `CatalogAdminController<T>`", "state machines use `TransitionTable<TEnum>`", "money uses `Money`, `CurrencyScale` and `IMoneyFormatter`" (section 12, rules for every module) | True for most catalog pages. Not for project, task, change order, expense, time approval and billing review states, and not for several money labels | Findings X-03 and X-04 |
| P-29 ◆ | "Providers per vendor" for RMM (M19), beside accounting providers that are modules; the catalog says "a provider feature per tool" | The NinjaOne provider is a feature inside the base RMM module | Decide once (finding D-04, WP-16b) and make the plan and the catalog agree |
| P-30 ◆ | M11 names staff ids for the project manager and the task assignee | User ids for the manager, the assignee and the team members, so a staff member without a user can't be on a project | Finding A-06 |
| P-31 | `building-blocks.md` row "The universal work item": do not create another task or work-item record | `ProjectTask`, `IWorkItemSource` and the planning board exist and are in the catalog | Rewrite the catalog row (finding X-09) |
| P-32 ◆ | Pull request #1378 holds the plan | #1558 carries a newer copy of both documents (the two documents differ by 43 added and 30 removed lines) | Close #1378 in favor of the copy in #1558, or merge it first and rebase; two copies will drift |

## 1.7 Sources

Standards and public guidance cited above:

- NIST SP 800-63B-4, authentication assurance levels: <https://pages.nist.gov/800-63-4/sp800-63b/aal/>
- CISA advisory AA22-131A, protecting against cyber threats to managed service providers and their customers: <https://www.cisa.gov/ncas/alerts/aa22-131a>
- OWASP Application Security Verification Standard 5.0: <https://github.com/OWASP/ASVS>
- WCAG 2.2 as ISO/IEC 40500:2025: <https://www.w3.org/WAI/news/2025-10-21/wcag22-iso>
- PMI, *A Guide to the Project Management Body of Knowledge*, eighth edition: <https://www.pmi.org/standards/pmbok>

The product research (public help centers, product pages and release notes of the leading MSP and project-services products, read in December 2026) is kept outside the repository, as D-28 requires.
