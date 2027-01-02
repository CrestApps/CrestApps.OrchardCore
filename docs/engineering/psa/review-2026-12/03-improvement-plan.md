# 3. Improvement plan

This is the plan both reviews agree on. Every finding of chapters 1, 2 and 4 is assigned to one work package, to a decision for the maintainer (3.8), or to "not planned here" (3.9). A package is one branch and one pull request against `ma/professional-services-platform-implementation-6c7235`, with a commit per finding.

The first version of this plan had 31 packages in four waves. The second review (chapter 4) found that its first wave did not close the security findings, that packages running side by side edited the same files, and that a third of the packages were too large. This version has 59 smaller packages in four steps: 25 small, 24 medium and 10 large.

## 3.1 Rules for every package

**Reuse.** The pull request says which step of the reuse ladder each change takes (use, extend, add the extension point to the owner, extract, keep private). Before a package extracts or adds anything, it searches `src/Abstractions`, `src/Core` and the catalog for the behavior, not only for the name: ten fixes of the first version proposed something that already existed (4.5). A package updates only its own rows of `docs/engineering/building-blocks.md`.

**Tests, written first.**

| Kind | Where | When it is required |
| --- | --- | --- |
| Unit tests | `tests/CrestApps.OrchardCore.Tests/<Area>` | Always. A security fix starts with a test that fails on the current code and is named for what it prevents |
| Integration tests on a real database | `tests/CrestApps.OrchardCore.ProfessionalServices.IntegrationTests` | Anything with a lock, an index, a migration, a permission checked over HTTP, or a feature that must run without another (a feature activation test) |
| Architecture tests | `tests/CrestApps.OrchardCore.Tests/Architecture` | When a rule can be guarded: a feature dependency, a forbidden reference, a pattern that must not come back |
| Record isolation probes | `tests/CrestApps.OrchardCore.Tests/Architecture/Isolation`, one new probe file per package | Every new or changed way in to a record family |
| Browser journeys | `tests/CrestApps.OrchardCore.PlaywrightTests/<Feature>`, with the features added to `SiteFixture.Features` | Every package that adds or changes a screen: the main task end to end at `Viewport.Desktop` and `Viewport.Phone`, each page ending with `PageAssert.NoFindings`, screenshots saved with `SitePage.ScreenshotAsync`. A screen that already has a journey in `tests/CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests` keeps it up to date there as well |
| JavaScript tests | `tests/js` | Any change to a script or to a view with a script |

**Every way in.** A refusal is the same on the page, the API, the AI tool, the workflow activity, the import and the recipe step (`AGENTS.md`, tool access rules). A check that needs the caller goes where the caller is known (the editor, the API); a rule about the data itself goes in the handler or the service.

**Golden data.** The fixtures under `tests/fixtures/psa` are checksummed and a package never edits one (D-18). A change that alters a golden result stops and asks the maintainer, who writes the new cases first.

**Build and checks, run locally.** No workflow builds a pull request into this branch (4.6, PL-1). Before the pull request is opened, the package builds the projects it changed with analyzers on and warnings as errors, runs the test classes that cover the change, and runs `npm run lint`, `npm test` and `npm run rebuild` when a script, style or view with script changed. The pull request lists what ran and what did not. A manual Full - CI run on the package branch is asked for before merge.

**User interface and experience.** A changed screen keeps the patterns of the other modules:

- lists through `<admin-list>` with `SummaryAdmin` and `SummaryAdminGrid`, in both layouts and both row action modes, search in the action bar, filters in the toolbar;
- form buttons in `action-bar-bottom`; cards from placement; labelled fields;
- the shared pickers, never a typed id; `crestapps-repeater` for rows; a `<breadcrumb>`;
- sentence case (activity and event names stay in Title Case); dates through `ILocalClock`; money through `IMoneyFormatter`;
- a front-end page in the CrestApps Theme with Bootstrap classes and variables, in light and dark mode.

The pull request carries the UX checklist of `AGENTS.md` for each screen: layout and hierarchy, the empty, loading, error, expired-link and no-permission states, a keyboard-only pass with visible focus, screenshots at both widths, and a manual pass on a fresh site with the browser console open. A package that only moves code must leave every screen looking and behaving as before, and its journey proves it.

**Data.** The records this pull request adds are on no released site, so they change in place until the first release. After it, and for anything already on `main`, migrations are additive, read old and new data side by side, and report their verification to the log and to administrators (D-19); `MigrationAdditiveOnlyGuardTests` guards it. A stored document that moves to another assembly keeps its stored type name.

**Security records.** A new money, cost or security permission is added to `ProfessionalServicesSecurityCriticalPermissionsTests` and granted to the recipe roles that need it. A test named in `docs/engineering/psa/security/*.md` keeps its name or the page is updated.

**Documentation.** The module README, both manuals under `src/CrestApps.Docs/docs` with `npm run check:manuals`, `docs/feature-reference.md`, the changelog (`docs/changelog/3.0.0.md`, one titled block per package), the package's own module section of `psa-platform-plan.md`, and the skill under `.agents/skills` that describes a changed extension point (a new one for a new extension point). No product names.

## 3.2 Lanes and shared files

A lane is one implementer working through its packages in order, each branch stacked on the last. Lanes run side by side. The "after" column of 3.3 names every other package that must merge first.

| Lane | Projects |
| --- | --- |
| A Projects | `Projects`, `Projects.Core`, `Projects.Abstractions` |
| B Planning and boards | `ResourcePlanning.*`, `Boards.*` |
| C1 Estimates and billing | `Invoicing`, `Invoicing.Core`, `Invoicing.Abstractions` |
| C2 Expenses | `Expenses.*` |
| D Rates and time | `Rates.*`, `TimeTracker.*`, `TimeTracker.Approvals` |
| E Accounting sync | `AccountingSync.*`, `DataConnectors.*` |
| F Monitoring | `Integrations.Rmm.*`, `Webhooks.Core` |
| G1 E-mail channel | `Omnichannel.Messaging.Email.*` |
| G2 Ticket e-mail | `Tickets.Email` |
| H Inventory | `Inventory`, `Inventory.Core` |
| I Sign-in and approvals | Users (session policy), `Approvals.*`, the role and settings steps of the `ProfessionalServices` recipe |
| N Analytics and AI | `ProfessionalServices.Analytics`, `AI.Suggestions.*` |
| J Tickets | `Tickets`, `Tickets.Core`, `Tickets.Abstractions`, `Tickets.Changes`, `Tickets.Assets`, Service Levels |
| K1 Knowledge base | `KnowledgeBase` |
| K2 Assets and record links | `Assets.*`, the record link store |
| L PSA shell | `ProfessionalServices`, `ProfessionalServices.Portal`, Users (account home) |
| M Shared platform | `CrestApps.OrchardCore.Core`, `.Abstractions`, `.YesSql.Core`, `Resources` |

**Files every package may touch.**

- `CrestApps.OrchardCore.slnx` and the targets project: add only your own lines, in place; never re-sort.
- `building-blocks.md`: WP-00 merges first; then only your own rows; never reflow a table.
- `professional-services.recipe.json` and `professional-services-demo.recipe.json`: add only your own lines to a role or a feature list, rebase before merge and rerun `ProfessionalServicesRecipeTests`.
- The changelog, `sidebars.js` and `feature-reference.md`: one titled block per package.
- Public API baselines, `wwwroot` builds and ratchet numbers: regenerate after a rebase; never merge by hand.
- `ProfessionalServicesSiteFixture.cs`, `SiteFixture.Features`, `ProfessionalServicesTenant.cs`: append only.
- `Directory.Packages.props`: no package changes it; if one must, in a pull request of its own.

## 3.3 Schedule

| Step | Lane | Package | Size | After |
| --- | --- | --- | --- | --- |
| 1 | Docs | WP-00 Plan and catalog corrections | S | — |
| 1 | A | WP-01 Projects: references, time logging, change order decisions | M | — |
| 1 | C1 | WP-02a Estimates and billing: decisions, review, posting rules | M | — |
| 1 | C2 | WP-02b Expenses: withdrawn requests, references, locked changes | S | — |
| 1 | E | WP-03 Accounting Sync: the refresh token secret | S | — |
| 1 | F | WP-04 RMM: permissions, the webhook key, one ticket per alert | S | — |
| 1 | G1 | WP-05a E-mail push endpoints | M | — |
| 1 | G1 | WP-05b The mailbox token's destination | S | WP-05a |
| 1 | G2 | WP-05c Replies by e-mail | M | — |
| 1 | H | WP-06 Inventory: notices, references, cost, literals | M | — |
| 1 | I | WP-07a Decision links and recipe roles | S | — |
| 1 | I | WP-07b Idle timeout and polling pages | S | WP-07a |
| 1 | N | WP-07c Analytics and AI permissions | S | — |
| 1 | N | WP-35 KPI figures | M | WP-07c |
| 1 | D | WP-31 Time approval: pending requests and locked changes | S | — |
| 1 | D | WP-36 Time accepted from an AI suggestion | S | WP-31 |
| 1 | K1 | WP-32 An approved article is the reviewed text | S | — |
| 1 | J | WP-33 Standard change templates need a second person | S | — |
| 1 | K2 | WP-34 Asset serial matching; record link indexes | S | — |
| 1 | L | WP-37 Portal approvals list | S | — |
| 2 | A | WP-08 Projects structure | M | WP-01 |
| 2 | B | WP-09a Resource Planning without Workforce | M | — |
| 2 | B | WP-09b Boards navigation | S | WP-09a, WP-07b, WP-08 |
| 2 | D | WP-10a One billable rule; minutes and local days | S | WP-31, WP-36, OD-14 |
| 2 | D | WP-10b Work Roles feature; Rates without Staff | M | WP-10a, WP-08, WP-09a |
| 2 | D | WP-10c Currency list fallback | S | WP-10b, WP-02b |
| 2 | C1 | WP-11 Approvals required for expenses and estimates | L | WP-01, WP-02a, WP-02b, WP-08 |
| 2 | J | WP-12 Ticket links, contracts, recurring errors | M | WP-33, WP-05c, WP-34 |
| 2 | J | WP-12b Standard changes on ticket templates | M | WP-12 |
| 2 | K1 | WP-13a Knowledge base contracts and reminders | M | WP-32 |
| 2 | K2 | WP-13b Assets and record links | M | WP-34, WP-06 |
| 2 | G1 | WP-14 Open inbound e-mail sources | S | WP-05b |
| 2 | E | WP-15 Accounting Sync: entry handlers, the shared runner, a provider base | M | WP-03 |
| 2 | F | WP-16a Monitoring alerts without Tickets | M | WP-04 |
| 2 | F | WP-16b The NinjaOne provider as a module | S | WP-16a |
| 2 | F | WP-16c One webhook accept-and-dispatch helper | S | WP-15, WP-16a |
| 2 | H | WP-17 `Inventory.Abstractions` | M | WP-06, WP-13b |
| 2 | L | WP-18a The portal on the account home | M | WP-37, WP-12, WP-13a, WP-07a |
| 2 | L | WP-18b A setup guide block | M | WP-18a |
| 2 | M | WP-28a Workflow library | M | — |
| 2 | M | WP-30a One-type-per-file ratchet | S | — |
| 3 | E | WP-19 OAuth for outside APIs in Data Connectors | L | WP-14, WP-15, WP-16b |
| 3 | D | WP-20a Time billing as a feature | L | WP-10b, WP-11 |
| 3 | D | WP-20b Entry fields, rate scopes, the time card, the period setting | M | WP-20a |
| 3 | N | WP-21a Insights block and widget | L | WP-35, WP-12 |
| 3 | N | WP-21b KPIs to their owners | L | WP-21a, WP-10a |
| 3 | J | WP-22 Recurrence math in Calendars | M | WP-10a, WP-12 |
| 3 | J | WP-23 Escalation chains on Service Levels | L | WP-22, OD-19 |
| 3 | A | WP-24 One record team, in Staff | L | WP-08, WP-09a, WP-11 |
| 3 | M | WP-25a Catalog controller hooks | S | WP-24 |
| 3 | M | WP-25b Shared catalog views | M | WP-25a, WP-22, WP-23 |
| 3 | M | WP-25c Repeater options | S | — |
| 3 | C2 | WP-26 Expense items on drivers; one charge target | L | WP-20b, WP-24 |
| 3 | N | WP-27 Suggestion pages on drivers | M | WP-21a |
| 3 | M | WP-29a Record scope filter | M | WP-25a |
| 3 | M | WP-29b Audit recorder | S | — |
| 3 | M | WP-29c Record usage | S | — |
| 4 | M | WP-28b Modules onto the workflow library | L | all lanes done |
| 4 | M | WP-30b One public type per file; small helpers | L | WP-28b |

Step 1 closes every security finding and every wrong result. Its 20 packages change different files, apart from the shared files of 3.2, and can all start at once.

## 3.4 Step 1: security and wrong results

### WP-00 Plan and catalog corrections (documents only) · S

- **Fixes:** P-01 to P-09 (text), P-26, P-28 to P-31, PN-7, PN-9, PN-10, the stale text of plan decision D-06, X-09.
- **Changes:** `psa-platform-plan.md`: the corrections of chapter 1 as amended by 4.3 (the session limits are stricter than the standard, only the citation is old; WCAG 2.2 AA named with the manual checks listed as open; M11 quoted correctly); a "Next" section that lists P-10 to P-25 and PN-2 to PN-8 with their homes; the APIs, webhooks and seams of section 18 that are not built marked as deferred; M10 names Signatures and Proposals; the decision link route added to section 16.4. `building-blocks.md`: the work item row rewritten, row 262 deleted, row 267 names `StringTruncation`, the record scope row brought in line with the code.
- **Not in it:** P-01's project-services baseline needs product research that D-28 keeps outside the repository; the maintainer supplies it. P-32 (close #1378) is an action for the maintainer.
- **Tests:** a search that no product name was added.
- **Done when:** the catalog has no two rows for one concept, and the plan describes what is built.

### WP-01 Projects: references, time logging, change order decisions · M · lane A

- **Fixes:** S-08 (a), S-09, S-02 (a), SN-1 (change orders), SN-2.
- **Changes:**
  - The project editor and `api/projects/v1` check that the caller may view a changed account or agreement, through the content item source with a type check. The project handler checks that the agreement belongs to the account. The recipe's Project Manager role gets the agreement view it lacks.
  - `ProjectTaskTimeController`: require `TrackOwnTime`, a self-service stage, and that the caller is the task's assignee, on the team or the manager.
  - The change order service refuses a decision while an approval request is pending, whoever asks: the page, the portal, the workflow task. The author never decides. `ChangeOrderApprovals` gains a cancel step that returns the order to Draft after checking its status and version.
  - Assumes OD-15: the provider's approval comes before the customer's.
- **Tests:** unit tests for each refusal; integration tests that post another account's agreement through the editor and the API, withdraw then approve, decide from the portal while pending, post `LogTime` directly as a viewer and with a stage that is not self-service, and that a project made by quote conversion and by a workflow still saves; a browser journey that logs time as a team member and shows the "waiting for review" state on the page and the portal, at both widths.
- **UX:** refusals are validation messages on the field or a warning notice; a viewer without the right sees no "Log time" button; the portal shows "waiting for review" instead of the decision buttons.
- **Done when:** a read-only viewer can't log time, a project can't point at another account's agreement, and no path decides a change order past a pending request.

### WP-02a Estimates and billing: decisions, review, posting rules · M · lane C1

- **Fixes:** S-02 (b), SN-1 (estimates), S-06, S-14 (posting rule), S-15 (margin reasons), ABN-2, X-04 (the posting rule label).
- **Changes:**
  - The estimate service refuses a page decision while a request is pending; a canceled request returns the estimate to Draft, with no reason needed.
  - "Unbilled charges" and recurring plans offer an item a source made only once it is approved. Charges entered by hand, and charges from before review existed, stay billable as they are.
  - A posting rule acts only while its saver is enabled and not locked out; it gets a currency, and a rule with a limit and no currency matches the base currency only.
  - Margin reasons leave the history and the "needs approval" notice; they show only with the cost permission.
- **Tests:** unit tests per rule; integration tests for withdraw then decide, for invoicing a pending source item with `ManageInvoices` only, for a hand-entered charge and a charge from before the upgrade (both still billable), and for a limit against another currency; a browser journey of an estimate waiting for approval and of the unbilled charges card.
- **UX:** the estimate page says where the decision is made and links to the request; the posting rule editor shows the currency beside the limit.
- **Done when:** no page decides past a pending request, and no item a source made reaches an invoice without a reviewer or a posting rule.

### WP-02b Expenses: withdrawn requests, references, locked changes · S · lane C2

- **Fixes:** S-02 (c), S-08 (b), ABN-1 (expenses).
- **Changes:** `ExpenseReportApprovals` gains a cancel step that returns a Submitted report to Draft, after checking the status and version (a cancel also arrives when a request is replaced). The expense workflow task refuses while a request is pending. The controller checks that the caller may view a posted account, agreement and project, with a type check, and resolves titles only for references that passed. The decision commands use `LockedChanges.ChangeLockedAsync` with a fresh read.
- **Tests:** unit tests; an integration test with two sessions that approve and reject at once; withdraw then approve; a content item id that is not an account returns no title; the expense journey with a withdrawn request.
- **UX:** the report page says where the decision is made.
- **Done when:** a withdrawn request leaves nothing to approve, and an expense can't be charged to a record its author can't see.

### WP-03 Accounting Sync: the refresh token secret · S · lane E

- **Fixes:** S-10.
- **Changes:** the sync names its own secret; the settings card replaces the secret picker with a write-only field that saves the first refresh token into that secret; the token URL and the API base must be https and on the hosts each provider declares, sandbox hosts included. No migration: the module is on no released site.
- **Tests:** unit tests that a token request to another host or over http is refused and that a secret of another name is never read or written; an integration test that a new site connects from the settings page.
- **UX:** the card shows "Connected" or "Not connected" and the provider's name; the token field behaves like every credential field ("leave empty to keep").
- **Done when:** no setting lets the sync read or overwrite a secret it did not create.

### WP-04 RMM: permissions, the webhook key, one ticket per alert · S · lane F

- **Fixes:** S-11, CDN-5.
- **Changes:** `ViewRmmAlerts` and `ManageRmmMappings`, implied by `ManageIntegrations`, applied to the pages and the report data sets and granted to the recipe's service roles; the webhook key is entered with `<secret-input>` and saved through the data connection's secret manager, only for a connection of the RMM connector, only with the right to manage data connections, and only after the connection validates; the alert is staged before its ticket, so both commit together.
- **Tests:** unit tests for the permissions and for a posted connection id of another connector; a refused form writes no secret; an integration test that a failure after the ticket leaves no second ticket on retry; the connection editor journey.
- **UX:** the key field behaves like every other credential field.
- **Done when:** a service manager reads alerts without the integrations permission, and the editor can't write into another block's data connection.

### WP-05a E-mail push endpoints · M · lane G1

- **Fixes:** S-12.
- **Changes:** the Gmail push endpoint verifies the signed token: issuer, audience, signature and the push service account, with the two settings and their fields this needs. Both push endpoints queue the mailbox read through `IProviderWebhookInbox`. The Graph endpoint finds the subscription by id. Once the token is checked, the site's inbound key leaves the push URL.
- **Tests:** unit tests for a wrong issuer, audience, signature and service account, and an expired token; an integration test that a push is processed once after a restart; the address settings journey.
- **UX:** the two new settings sit on the address's push card with a hint that says where to find the values.
- **Done when:** a push the provider did not sign is refused, and the inbound key is in no provider's settings.

### WP-05b The mailbox token's destination · S · lane G1 · after WP-05a

- **Fixes:** S-07, X-16 (telemetry, the push URL).
- **Changes:** XOAUTH2 is offered only to the provider's own hosts, enforced where the sign-in is made and in `EmailAddressSettingsRule`, so a recipe can't skip it; changing the host, port, security or user of a connected address disconnects it. The quarantine pruning task uses `BackgroundTaskTelemetry`; the push endpoints get named routes and their URL comes from `SiteUrlGenerator`.
- **Tests:** unit tests for the host rule through the editor and through a recipe; the address settings journey with a changed host.
- **UX:** the page explains why a changed host needs a new sign-in.
- **Done when:** a mailbox token goes only to its provider.

### WP-05c Replies by e-mail · M · lane G2

- **Fixes:** S-13, S-14 (agents).
- **Changes:** only the requester, the participants and people of the ticket's account write a public reply, and only after the sender's domain check passes; any other mail that carries the reference becomes an unverified note that agents see with a warning. Header threading keeps an inbound id only when the sender matches. An unconfirmed address is not a requester. A disabled or locked-out agent's mail is not a reply.
- **Tests:** unit tests for each rule, including a stranger who holds the reference and a customer replying to their own first message; the e-mail-to-ticket journey extended with an unverified reply.
- **UX:** the unverified note uses the warning style the agent path already has.
- **Done when:** a forged reply can't reopen a ticket as the requester.

### WP-06 Inventory: notices, references, cost, literals · M · lane H

- **Fixes:** S-01 (all eight lines), S-08 (c), S-15 (cost), D-08 (kinds and routes).
- **Changes:** one notifier extension for plain service text, used by the five Inventory lines and by the one line each in Shipping, Tickets and Assets, with a lint test that fails on `new LocalizedHtmlString(x, x)`; the requisition controller checks a posted account and demand record where the caller is known, with a type check; supplier and unit cost show only with `ManageRequisitions`, and a posted cost without it is ignored; demand kinds and links come from `IRecordDirectory` and `TicketsConstants.RecordKind`, the account search route from `AccountsConstants.RouteNames.Search`.
- **Not in it:** the default currency (no owner contract exists yet) and the Assets upsert (WP-13b, after WP-34).
- **Tests:** unit tests for a title with markup and with a brace, the reference checks, a posted cost, and a content item id that is not an account; the procurement journey.
- **UX:** nothing changes on screen except that cost columns are hidden without the permission.
- **Done when:** a product title with markup is shown as text everywhere, and a requester sees no cost.

### WP-07a Decision links and recipe roles · S · lane I

- **Fixes:** S-03, SN-4, S-16; P-07 and PN-1 once OD-12 is decided.
- **Changes:** `RequireSignedInDecision` is set on the change and knowledge article types; an approval kind with no registered type needs sign-in; the recipe's Sales and Account Manager roles lose `EditContent` and `PublishContent` and get the permissions of the account content type.
- **Blocked part (OD-12):** every staff role and the `Staff` role in `RoleLoginSettings`, passkeys turned on, the password minimum raised and composition rules off. It changes approved decision D-20.
- **Tests:** integration tests for the decision link of a change, a knowledge article and a workflow request, with and without sign-in; the PSA security tests for the two roles; a browser journey of the link page, including the expired-link state.
- **UX:** the link page asks to sign in and returns to the decision.
- **Done when:** a forwarded link alone decides nothing, and no default role can publish a page.

### WP-07b Idle timeout and polling pages · S · lane I · after WP-07a

- **Fixes:** S-17.
- **Changes:** the polling endpoints of Dispatch, Calendars, Messaging (the attention badge and hub long polling), Boards, Contact Center, Workforce adherence and activity completion are marked `[NotUserActivity]`, with an architecture test that fails on an unmarked endpoint a script polls.
- **Tests:** an integration test of the idle timeout with a polling page open; the architecture test.
- **UX:** none.
- **Done when:** an open board no longer keeps a session alive past the idle limit.

### WP-07c Analytics and AI permissions · S · lane N

- **Fixes:** S-18, S-19.
- **Changes:** `ViewSiteWideProfessionalServicesTrends` for the snapshot data set and trend; `ManageProfessionalServicesInsights` for dismiss, handle and reopen, which also requires seeing every reason of the card; AI Suggestions depends on Rate Limits and has a `RequestAISuggestions` permission; triage applied without a person never moves a ticket to another desk or sets the top priority. The new permissions are granted to the recipe roles that have the actions today.
- **Tests:** unit tests for each permission, for a person who sees part of a card, and for the triage limits; a browser journey of the insights page as a viewer and as a manager.
- **UX:** a viewer sees cards without the dismiss and handle buttons.
- **Done when:** a narrower scope never sees site-wide totals, and a view permission changes nothing.

### WP-35 KPI figures · M · lane N · after WP-07c

- **Fixes:** EXN-1, EXN-3 to EXN-8.
- **Changes:** project time is found through the entry's source and the task's project, and the contract value is passed apart from the budget; the Tickets data set publishes `AgentReplyCount` (one column, lane J) and first contact resolution uses it; labor cost is summed per entry from the rule the project cost source uses; entitlement consumption shows each balance's own used amount and period; the satisfaction response rate uses a real "sent" value or is removed; backlog and unbilled work are counted as of the day or labelled as current; a trend leaves a gap for a night with no data.
- **Tests:** `ProfessionalServicesKpiLoaderTests` cases that log time on a task, open a ticket with a message, and cover each changed figure. The golden fixtures build their input directly, so they prove nothing here; a figure that changes a golden case stops for the maintainer.
- **UX:** the reports keep their names and places; a figure labelled "current" says so in its column title.
- **Done when:** project margin includes labor, and each changed figure has a loader test.

### WP-31 Time approval: pending requests and locked changes · S · lane D

- **Fixes:** S-02 (d), ABN-1 (time approval).
- **Changes:** a Workforce timesheet approval skips a Time Tracker period that has a pending approval request; the approve, reject and recall commands use `LockedChanges.ChangeLockedAsync` with a fresh read.
- **Tests:** a unit test for the skipped period; an integration test with two sessions that approve and recall at once.
- **UX:** none.
- **Done when:** a timesheet approval never skips a policy's stages, and two decisions at once leave one result.

### WP-36 Time accepted from an AI suggestion · S · lane D · after WP-31

- **Fixes:** EXN-2.
- **Changes:** an accepted time suggestion is saved with the source and reference that the record's owner uses for logged time, through an owner contract per record kind, and leaves `ChargedTo` for the charge resolvers.
- **Tests:** an integration test that accepts a suggestion on a ticket and on a project task, then posts the period.
- **UX:** none.
- **Done when:** accepted time posts and shows in the ticket's and the project's totals.

### WP-32 An approved article is the reviewed text · S · lane K1

- **Fixes:** S-04.
- **Changes:** the approval request keeps a hash of the article's content; the decision is refused when the content changed since the request, as estimates do with the offer hash.
- **Tests:** unit tests for an edit after the request and for no edit; the article life cycle journey.
- **UX:** the refusal says the article changed and offers to ask again.
- **Done when:** approving never publishes text nobody reviewed.

### WP-33 Standard change templates need a second person · S · lane J

- **Fixes:** S-05.
- **Changes:** only a change that was approved, or a holder of `ApproveChanges` who did not write it, can be made a template; editing a template's plan fields needs `ManageChanges` and lapses its approval.
- **Tests:** unit tests for each rule; the change journey with a standard change.
- **UX:** the template switch is hidden or disabled with a hint when the rule is not met.
- **Done when:** one person can't schedule a change that nobody else saw.

### WP-34 Asset serial matching; record link indexes · S · lane K2

- **Fixes:** SN-3, CDN-1.
- **Changes:** discovery adopts an asset by serial number only when its owner is the same or none and the maker agrees; otherwise it makes a new asset. The record link indexes start with the record id (the table is new, so its create step changes).
- **Tests:** a unit test that a device with another account's serial number makes a new asset; an integration test of the link queries.
- **UX:** none.
- **Done when:** a discovery run can't move another customer's asset.

### WP-37 Portal approvals list · S · lane L

- **Fixes:** EXN-9.
- **Changes:** the portal finds waiting approvals by approver, or pages until done.
- **Tests:** an integration test with more than 100 waiting tickets; the portal journey.
- **Done when:** the count and the list show every approval that waits for the viewer.

## 3.5 Step 2: couplings and copies inside one block

### WP-08 Projects structure · M · lane A · after WP-01

- **Fixes:** A-02, A-03, A-04, A-05 (after OD-13), X-03 (projects, change orders), X-04 (change order label), X-16 (the test hook in `Projects.csproj`).
- **Changes:** `WorkingCalendar.WindowsOn` answers from `HoursScheduleEvaluator.GetDayStretches`, and `IOpenHoursService.FindScheduleAsync` exposes the find that service already has; the timeline stays in `Projects.Core`. The project page's tabs come from a registry of names and order, each tab's content from display drivers with a display group per tab, with a Boards tab and a link to the project's task boards registered in a `[RequireFeatures]` startup; the page keeps its top tabs and loads one at a time (assumes OD-16). One task search on `ProjectTaskIndex` for the picker, the board and planning. `TransitionTable` tables for projects and change orders; the task table follows OD-13.
- **Tests:** the scheduler's golden networks unchanged; unit tests for an overnight window and a same-time window that pin Business Hours' answer; unit tests for the tables; the task search on PostgreSQL for letter case; a browser journey of every tab and of a tab added by a test module, at both widths.
- **UX:** the page looks as before; the task picker finds a task beyond the first 200.
- **Done when:** another module can add a tab to the project page, and Projects asks Business Hours for a day's open windows.

### WP-09a Resource Planning without Workforce · M · lane B

- **Fixes:** A-01, A-08, A-10.
- **Changes:** the Workforce shift source moves to a `[RequireFeatures(Workforce)]` startup; the capacity source kind becomes a string each source registers with its label, with a reader for the stored value and the index column kept; the feature declares Staff, Business Hours, Calendars, Teams and Skills; Calendars exposes one absence query for a set of users and a range (with its "marks absence" rule), and Workforce batch queries by worker; the planning grid's types are renamed and its file split.
- **Tests:** a feature activation test without Workforce; capacity unit tests with and without the Workforce source; the capacity profile recipe step still reads the four names; the planning board journey.
- **UX:** the source picker lists what is registered; without Workforce it offers contract hours and the shift pattern, with a hint.
- **Done when:** a site plans capacity without Workforce.

### WP-09b Boards navigation · S · lane B · after WP-09a, WP-07b, WP-08

- **Fixes:** A-07.
- **Changes:** Boards owns one navigation provider that places each source's shared and pinned boards under the source's menu and lists boards by index; the pin code leaves the Tickets menu (one edit in lane J); the legacy fallback boards stay.
- **Tests:** unit tests for the provider; a journey that pins a task board and finds it under Projects, and a ticket board under Tickets, once each.
- **Done when:** a pinned board shows under its source's menu, whatever the source.

### WP-10a One billable rule; minutes and local days · S · lane D · after WP-31, WP-36, OD-14

- **Fixes:** B-03, X-05, X-15, X-16 (the billable category code as a constant).
- **Changes:** one stage classifier contract in `TimeTracker.Abstractions` (billable, payable) used by the resolver, time approval, payroll inputs and the KPI loader, with the answer OD-14 gives for no stage and an unknown stage; `TimeEntry.Minutes` and one hours helper with one rounding, used by the Projects API, the project cost source, agreement usage, posting, time approval and the invoice time card; the six "local day" computations use `CalendarTime.ToLocal`.
- **Tests:** unit tests that pin the classifier and the rounding at the half. A golden case that changes stops for the maintainer.
- **Done when:** the places that ask "is this billable" agree, and the same minutes cost, bill and report the same.

### WP-10b Work Roles feature; Rates without Staff · M · lane D · after WP-10a, WP-08, WP-09a

- **Fixes:** B-02. Assumes OD-8 (work roles stay a feature of the Rates module).
- **Changes:** a `Rates.WorkRoles` feature (catalog, pages, picker, the staff work role card) with no dependency on Staff or Time Tracker; Rates depends on it; the cost of an hour and a person's default role come through seams that a `[RequireFeatures(Staff)]` startup fills; the time-entry defaults move to a `[RequireFeatures(TimeTracker)]` startup; Projects depends on Work Roles, not on Rates. Resource Planning gets no new dependency. The migration does not create the work role table twice.
- **Tests:** feature activation tests for Work Roles alone and for Projects without Rates; the rates golden fixtures unchanged; a journey of the work roles and rate card pages.
- **UX:** work roles and rate cards stay where they are in the menu.
- **Done when:** Projects runs without rate cards.

### WP-10c Currency list fallback · S · lane D · after WP-10b, WP-02b

- **Fixes:** B-09 (first half).
- **Changes:** the currency pickers of Rates, Expenses and Projects fall back to `CurrencyCodes.All` when the site's managed currencies are not available, instead of a text box.
- **Tests:** unit tests with and without Products; the rate card journey.
- **Done when:** no currency is typed by hand.

### WP-11 Approvals required for expenses and estimates · L · lane C1 · after WP-01, WP-02a, WP-02b, WP-08

- **Fixes:** B-04 (expenses, estimates), X-03 (expenses), X-04 (expense limit labels, in the base currency), X-10 (expenses, estimates), X-11 (billing review, the id helper).
- **Changes:** Expenses and Estimates depend on Approvals. A default policy per type is seeded, as `TimeApprovalPolicySeeder` does (assumes OD-17), and requests are created for records already waiting, so no record is stranded. The private decision paths go, and one guard beside `IApprovalRequestManager` replaces the per-service checks of step 1. Who decided is read from the request; history goes to Timeline; the old fields stay readable. Expense states on a `TransitionTable`. The billing review service uses `LockedChanges`. The id helper is `TimelineEntryIds.FromSource`, called with the same single string, so no id changes.
- **Tests:** unit tests for the table and the guard; an integration test that a site with no policy of its own gets the seeded one and a waiting report gets a request; an upgrade test that a report decided before still shows who decided; a test that existing ids are unchanged; the expense and quote journeys.
- **UX:** the approval panel on the report and the estimate is the Approvals module's own.
- **Done when:** neither record keeps "decided by" fields of its own for new decisions, and no record waits without a request.

### WP-12 Ticket links, contracts, recurring errors · M · lane J · after WP-33, WP-05c, WP-34

- **Fixes:** C-01, CDN-2, CDN-3, CDN-4, C-04 (Tickets).
- **Changes:** a `TicketPart` content handler mirrors links written by a recipe or an import, and ticket-to-ticket kinds are refused outside the ticket service; the link copy logs its counts, notifies administrators and shows its state; `professional-services-migration.md` names the release that removes the old index. Nothing is deleted yet. `IChangeService`, `IChangeObserver`, `ITicketEmailObserver` and `TicketEmailKind` move to `Tickets.Abstractions`. A recurring schedule keeps its last error, shows it in the list and tells its observers.
- **Tests:** unit tests for the handler and the refused kinds; an integration test of a failed copy; the recurring ticket journey with a refused occurrence.
- **UX:** the schedule list shows the last error in the row.
- **Done when:** every writer of a ticket link reaches both stores, and a failed copy is reported.

### WP-12b Standard changes on ticket templates · M · lane J · after WP-12

- **Fixes:** C-03.
- **Changes:** a `DisplayDriver<TicketTemplate>` in Changes stores the change fields in the template's `Properties`; a hook lets `ApplyAsync` put them on the new item; Changes depends on Ticket Templates; `IsTemplate` and its index column go (in place before the first release). The rule of WP-33 moves with it.
- **Tests:** unit tests for a template with change fields applied by the page, by a recurring schedule and by fulfilment; the change journey.
- **UX:** standard changes are picked where ticket templates are picked.
- **Done when:** Changes has no template concept of its own.

### WP-13a Knowledge base contracts and reminders · M · lane K1 · after WP-32

- **Fixes:** C-04 (Knowledge Base), C-05 (articles), X-16 (feature id).
- **Changes:** a `KnowledgeBase.Abstractions` project with the life cycle contracts and the feature ids; the article review reminder becomes a follow-up kind, scheduled when the review date changes.
- **Tests:** unit tests for the schedule; the article life cycle journey.
- **UX:** reminders arrive as they did.
- **Done when:** another module can observe an article's life cycle without referencing the module.

### WP-13b Assets and record links · M · lane K2 · after WP-34, WP-06

- **Fixes:** C-09, C-10, C-05 (assets), D-05, S-20 (as a design point).
- **Changes:** the record link store gets filtered, paged list and count methods and one "links of these records" query, and an optional "can link" rule per kind. Licence installs use the existing `AssetLinkKinds.InstalledOn` link, with the seat limit counted under a lock; the licence recipe step and workflows change with it (in place before the first release). Warranty and expiry notices become follow-up kinds anchored at "end date minus lead days", scheduled by every path that writes the date, with a backfill for assets that already have dates. The Assets service gets a public "find or adopt by key and serial number", registered by the base Assets feature; Inventory's delivery calls it and keeps its own write rules.
- **Tests:** unit tests for the follow-up schedules and the backfill; integration tests for paging links and for the seat limit under two sessions; a delivery of an adopted, discovered asset keeps its name and stage; a delivery does not take over another account's asset; an isolation probe for licence links; a journey of the licence page.
- **UX:** the licence page lists installs with the shared record links card.
- **Done when:** no private "reminded once" field is left in Assets, and "find or adopt" exists once.

### WP-14 Open inbound e-mail sources · S · lane G1 · after WP-05b

- **Fixes:** C-08.
- **Changes:** `EmailInboundMode` keeps its values and gains `Push`, with a string source name beside it; a stored `MicrosoftGraph` or `Gmail` is read as `Push` with `graph` or `gmail`; the settings page, the rule and the drivers list the registered sources, each with its own editor shape.
- **Tests:** unit tests with a source registered by a test module; an integration test that reads a stored `MicrosoftGraph` address; the address settings journey.
- **UX:** the source picker and its fields look as before.
- **Done when:** a new inbound source needs no change in the channel's views. A source that signs in also registers its OAuth provider.

### WP-15 Accounting Sync: entry handlers, the shared runner, a provider base · M · lane E · after WP-03

- **Fixes:** D-02, D-03.
- **Changes:** `IAccountingSyncEntryHandler` with `AddAccountingSyncEntryHandler<T>()` for all five kinds (invoice, credit note, void, payment import, deferred revenue release), registered in a `[RequireFeatures]` startup; the processor runs on `AddLeasedWorkRunner` after the runner gets an update on completion, a dead-letter hook and a counted retry; `AccountingProviderBase` holds `RequestId`, `Key`, `Date` and the connection prelude, while `Escape` stays per provider.
- **Tests:** the accounting sync integration tests unchanged; unit tests for a handler a test registers and for the three runner additions; the tests of the runner's other users.
- **Done when:** a kind of entry is added without changing the processor. Syncing bills needs a provider operation that is not part of this package.

### WP-16a Monitoring alerts without Tickets · M · lane F · after WP-04

- **Fixes:** D-04 (the ticket bridge).
- **Changes:** the base keeps the alert registry and saves an alert with no ticket; "an alert opens and solves a ticket", the desk fields, the required triage desk check and their editor card move to a `[RequireFeatures(Tickets)]` startup with a display driver; the connection recipe step keeps reading the desk ids. Accounts stays a dependency.
- **Tests:** a feature activation test without Tickets; the RMM integration tests unchanged; the connection editor journey with and without Tickets.
- **UX:** the editor shows the ticket card only when Tickets is on.
- **Done when:** the alert block runs without Tickets.

### WP-16b The NinjaOne provider as a module · S · lane F · after WP-16a

- **Fixes:** D-04 (the provider), P-29.
- **Changes:** the provider moves to its own module, as the accounting providers are; the plan and the catalog say the same. The module name follows OD-1.
- **Tests:** the provider's tests moved; a feature activation test of the base with no provider.
- **Done when:** the base module names no vendor.

### WP-16c One webhook accept-and-dispatch helper · S · lane F · after WP-15, WP-16a

- **Fixes:** D-07.
- **Changes:** one helper in `Webhooks.Core` for "accept, map the status, dispatch after the response", called by the Accounting Sync, RMM, Plaid and Mailchimp endpoints after their own checks; RMM reads the body with `RequestBodyReader`.
- **Tests:** unit tests for the helper; the Plaid and Mailchimp tests unchanged.
- **Done when:** the four receivers share that tail and keep their own verification.

### WP-17 `Inventory.Abstractions` · M · lane H · after WP-06, WP-13b

- **Fixes:** D-06 (first half).
- **Changes:** the contracts other modules read move to `Inventory.Abstractions`; stored documents keep their stored type name with `[SimplifiedTypeName]`, or stay where they are; Work Orders asks a service instead of querying `StockItemIndex`; Work Orders, Dispatch, Point of Sale, Assets and Agentic Commerce reference the new project.
- **Tests:** an upgrade test that reads stock items, movements and purchase orders saved before the move; the layering tests; the Inventory suites unchanged.
- **Done when:** no module references `Inventory.Core` only for a contract, and every stored record still loads.

### WP-18a The portal on the account home · M · lane L · after WP-37, WP-12, WP-13a, WP-07a

- **Fixes:** E-03, X-16 (PSA literals).
- **Changes:** each owner registers its account menu entry (requests, agreements, invoices, projects, help) and hides it itself where only account administrators may see it; the account home shows a tile description; the customer approvals page, its waiting banner and "share requests with my organization" move to Tickets Portal in a `[RequireFeatures(Accounts)]` startup; `/portal` and `/portal/approvals` redirect from a controller; `ProfessionalServicesPortalAccountPart` keeps its name.
- **Tests:** unit tests for tile visibility by role and feature; the portal isolation probes moved with their pages; a journey of the account home as a portal user and as a portal administrator, in the CrestApps Theme, light and dark, at both widths.
- **UX:** one customer home for every product, in the layout the store's account pages use; the tiles keep their order and wording; nothing the portal showed is lost (the banner, "Request a service", the administrator tiles).
- **Done when:** `ProfessionalServices.Portal` holds no page of its own.

### WP-18b A setup guide block · M · lane L · after WP-18a

- **Fixes:** E-04.
- **Changes:** `IStoreSetupStep` gains a guide name (a default member keeps the public API) and a state for a step whose feature is off; the Commerce, Workforce, field service and PSA guides register their steps with it; the Commerce AI tools filter by guide.
- **Tests:** unit tests for the four guides; a journey of the PSA and the store setup guides.
- **UX:** the four guides look the same.
- **Done when:** the four setup guides are one block.

### WP-28a Workflow library · M · lane M

- **Fixes:** X-01 (the library).
- **Changes:** a new project with the deferred trigger built on `DeferredWork.Add`, an event activity with no settings, a task base with one display driver, `CatalogChangedWorkflowHandler<T>`, one generic event view, and a registration that also supplies the schema on `WorkflowActivitySchemaDefinitionBase`; a catalog row and a skill. No module moves yet, so later packages that add activities use it from the start.
- **Tests:** unit tests for each piece; one test module that registers an event and a task.
- **Done when:** a new activity needs no base class of its own.

### WP-30a One-type-per-file ratchet · S · lane M

- **Fixes:** X-14 (the guard).
- **Changes:** a ratchet test that counts files with more than one public type and only lets the count shrink, beside `FileSizeRatchetTests`.
- **Done when:** no package can add a case.

## 3.6 Step 3: shared blocks

### WP-19 OAuth for outside APIs in Data Connectors · L · lane E · after WP-14, WP-15, WP-16b

- **Fixes:** D-01.
- **Changes:** first the small part: the existing client-credentials code becomes public and NinjaOne uses it, and the e-mail refresh gets a lock. Then one token service that takes the endpoint, client authentication, scope, secret name and lock key and returns the error code (revocation stays with the caller), and one guarded HTTP client for a data connection. Accounting Sync's "Connect" button is a new feature with its own redirect endpoint and permission.
- **Tests:** unit tests for each grant, rotation under concurrency and the single network policy; the data connector's tests unchanged; the mailbox sign-in and accounting integration tests; a journey of "Connect" against a test authorization server.
- **UX:** "Connect" and "Disconnect" look and read the same for a mailbox and an accounting package.
- **Done when:** the repository has one OAuth client.

### WP-20a Time billing as a feature · L · lane D · after WP-10b, WP-11

- **Fixes:** B-01, B-04 (time), X-03 (time approval), X-10 (time), X-11 (the posting id helper).
- **Changes:** a `TimeTracker.Approvals.Core` project holds the services and the missing interface members; a "Time billing" feature (rate snapshots, posting) apart from Time Approval, turned on by a migration for sites that have Time Approval and listed in the PSA recipe; time approval states on a `TransitionTable`; who decided read from the approval request.
- **Tests:** the time and month-end golden fixtures unchanged; a feature activation test for Time Approval without Rates; the time approval journey.
- **UX:** the approval pages look as before.
- **Done when:** a site approves time without rate cards.

### WP-20b Entry fields, rate scopes, the time card, the period setting · M · lane D · after WP-20a

- **Fixes:** B-05, B-06, B-07, E-06.
- **Changes:** `ApprovalId` and `PostedBillableItemId` leave the entry model for their owners' data; `WorkRoleId` and `ApprovalState` stay, since the entries page filters on them. Work Orders registers a billing rule that covers posting and agreement usage. The typed `Agreement` and `Project` properties and constants leave `RateRequest`, which keeps `Scopes`. With Time Billing on, the invoice editor's time card is hidden. The default approval period is a Time Approval setting on a period helper that does not need Payroll; `DefaultStageByDesk` is wired through a Tickets and Time Tracker bridge or removed.
- **Tests:** unit tests for the Work Orders rule and the period helper; the entries page journey.
- **UX:** the entries page looks as before.
- **Done when:** time reaches an invoice one way, and Time Tracker names no consumer.

### WP-21a Insights block and widget · L · lane N · after WP-35, WP-12

- **Fixes:** E-01, E-05, X-03 (insight cards).
- **Changes:** a small Insights block: the card store, its life cycle on a `TransitionTable`, open string kinds, and reason contributors that each owner registers with its visibility check, sentence and link, merged by kind and subject. `ProfessionalServices.Analytics` keeps what joins several owners. Open insights are a report and the widget is defined with `DefineReportWidgetAsync`, applying the viewer's access and keeping a link per row.
- **Tests:** unit tests for merging reasons from two contributors and for visibility; the insights journey.
- **UX:** the cards and the widget look as before.
- **Done when:** a product without PSA can show an insight card.

### WP-21b KPIs to their owners · L · lane N · after WP-21a, WP-10a

- **Fixes:** E-02, E-07.
- **Changes:** one owner at a time, each in its own commit: Tickets, Agreements, Invoicing and Time Approval publish their KPIs as reports or aggregated data sets with name constants; balances (backlog, unbilled work, receivables, recurring revenue) keep old open records when the period goes into the query; the reporting-currency converter moves to Exchange Rates and the row reader to `Reports.Core`; catalog row 101 changes. The unused KPIs go only with the fixture owner's agreement.
- **Tests:** loader tests per moved figure; a benchmark that the report no longer reads whole history.
- **UX:** the reports keep their names, places and figures.
- **Done when:** a product without PSA can show a ticket KPI.

### WP-22 Recurrence math in Calendars · M · lane J · after WP-10a, WP-12

- **Fixes:** C-02.
- **Changes:** the "next and due occurrences with an end rule, lead days and a catch-up cap" math moves beside `RecurrenceExpander`; recurring tickets, Work Orders' schedules and Invoicing's recurring plans call it. The run loops and the stored data stay.
- **Tests:** unit tests for daylight-saving changes, lead days, the end rule and catch-up; the three callers' tests unchanged.
- **Done when:** occurrence math exists once.

### WP-23 Escalation chains on Service Levels · L · lane J · after WP-22, OD-19

- **Fixes:** C-06, C-07 (Escalations).
- **Changes:** chains keyed by subject kind with registered action kinds in Service Levels, with their own once-per-timer mark; Tickets registers its actions; the chain editor is a card on the service level policy where that fits; the ticket escalation workflows, recipe and deployment steps follow.
- **Tests:** unit tests for the evaluator; an integration test with a work order subject; the escalation journey.
- **UX:** the chain editor keeps its fields and wording.
- **Done when:** a work order can have an escalation chain with no new code in Tickets.

### WP-24 One record team, in Staff · L · lane A · after WP-08, WP-09a, WP-11

- **Fixes:** A-06, P-30, X-10 (projects, allocations).
- **Changes:** a record-team value type, index and resolver in Staff; the account team and the project team use it; the project manager and the task assignee become staff ids; access scope follows; user ids with display names where login names were stored; the projects recipe keeps reading the old fields; personal data contributors updated. In place before the first release; an additive migration after it.
- **Tests:** isolation probes for the new scope; a fixture with staff who have no user; the access review source; the project team journey.
- **UX:** the team and assignee pickers are the staff picker.
- **Done when:** a staff member without a user can be on a project and be given a task.

### WP-25a Catalog controller hooks · S · lane M · after WP-24

- **Fixes:** A-09.
- **Changes:** save and redirect hooks on `CatalogAdminController<T>` beside the hooks it has; projects and boards move onto it; tasks, change orders and allocations stay hand-written, since they save through services with locks.
- **Tests:** unit tests for the hooks; journeys of the two moved pages compared by screenshot.
- **Done when:** a record with a per-record rule can use the base.

### WP-25b Shared catalog views · M · lane M · after WP-25a, WP-22, WP-23

- **Fixes:** X-02.
- **Changes:** Contact Center's `_CatalogList` partial moves to `Resources` with a parent breadcrumb and browser search as options, and shared create and edit views join it; the 17 new catalog pages use them.
- **Tests:** journeys of two catalog pages before and after, compared by screenshot, in both layouts.
- **Done when:** a catalog page needs no view of its own unless it differs.

### WP-25c Repeater options · S · lane M

- **Fixes:** X-13.
- **Changes:** `data-repeater-max` and picker start-up for a new row in `repeater.js`; the three views drop their inline scripts. Nested rows are not part of it.
- **Tests:** the JavaScript tests; a journey of one of the three pages.
- **Done when:** no view scripts a row limit.

### WP-26 Expense items on drivers; one charge target · L · lane C2 · after WP-20b, WP-24

- **Fixes:** B-08.
- **Changes:** the item editor through `IDisplayManager<ExpenseItem>`; Projects and Agreements add their pickers; one charge-target value and one resolver of the billed party shared by Rates, Expenses, time posting and `BillableItem`; the stored fields and the three index columns change in place before the first release, and the expense recipe keeps reading the old names.
- **Tests:** the expense golden fixture unchanged; unit tests for the resolver; the expense journey.
- **UX:** the item editor keeps its fields and their order.
- **Done when:** Expenses names neither Projects nor Agreements.

### WP-27 Suggestion pages on drivers · M · lane N · after WP-21a

- **Fixes:** E-08, EXN-10, X-03 (suggestions).
- **Changes:** display and edit through `IDisplayManager<AISuggestion>` with a driver per kind, in the kind's own module; each kind labels its result fields; a structured suggestion can be edited before it is accepted; suggestion states on a `TransitionTable`.
- **Tests:** unit tests per kind; the suggestions journey, with the empty, error and no-permission states.
- **UX:** fields have translated labels and show names, not ids.
- **Done when:** a kind adds its editor without changing the suggestions module.

### WP-29a Record scope filter · M · lane M · after WP-25a

- **Fixes:** X-06.
- **Changes:** a query filter helper in `YesSql.Core` for `SourceAccessScope` (all, none, of these), with the "match nothing" case in one place; the access services that fit use it (time approval's two-list scope does not); the two public access interfaces move to their `Abstractions`; catalog row 257 changes.
- **Tests:** isolation probes and permission tests for every family that moves.
- **Done when:** the sentinel is written once.

### WP-29b Audit recorder · S · lane M

- **Fixes:** X-07.
- **Changes:** a small `AuditTrail.Core` project with a recorder and a catalog audit handler base; the seven new audit trail files use it.
- **Tests:** unit tests; the audit trail tests of the seven modules unchanged.
- **Done when:** a module's audit trail is its events and nothing else.

### WP-29c Record usage · S · lane M

- **Fixes:** X-08.
- **Changes:** `IRecordUsage` keyed by `RecordRef` in the base `Abstractions`; Rates moves onto it. The ten older guards stay.
- **Done when:** a new "is it in use" guard has a contract to implement.

## 3.7 Step 4: repository-wide, last

### WP-28b Modules onto the workflow library · L · lane M

- **Fixes:** X-01 (the modules).
- **Changes:** the modules of this pull request move onto the library, one area per pull request; activity `Name` values stay; text that moves from a view to C# keeps its translation.
- **Tests:** one integration test per moved module that its events still fire; a journey that adds each kind of activity in the workflow editor.
- **Done when:** the modules of this pull request hold no trigger, base class or event view of their own. The rest of the repository follows OD-9.

### WP-30b One public type per file; small helpers · L · lane M · after WP-28b

- **Fixes:** X-12, X-14.
- **Changes:** about 315 files split, one area per pull request, with no behavior change; the four oversized classes named in X-14 are split by responsibility, each in its own pull request; `TrimToNull` and `ClaimsPrincipal.GetUserId()` in the base `Abstractions`, and `StringTruncation.Truncate` in place of the private copies (it keeps null as null).
- **Tests:** the ratchet of WP-30a reaches zero for the files this pull request added.
- **Done when:** the ratchet holds at zero.

## 3.8 Decisions for the maintainer

These change an approved decision, a public name, a golden result or the size of the program. A package that depends on one says so, and its blocked part waits.

| # | Decision | Recommendation | Blocks |
| --- | --- | --- | --- |
| OD-1 | Rename `Integrations.Rmm` (D-04) | Keep the name: the provider contract is device-shaped, not generic | The name of WP-16b's module |
| OD-2 | Record links in Resources and the solution-wide `Abstractions` (D-15, E-09) | Keep the placement; a feature of their own adds little | — |
| OD-3 | A money value type beside `CurrencyScale` (X-04) | Yes, in its own plan | — |
| OD-4 | A billing override on a time entry, and moving a charge before posting (P-10, P-12) | Yes to both, as audited commands. The override says whether the time still draws the allowance; a charge moves only before posting and before its period closes | Decide before WP-20b and WP-26 |
| OD-5 | Co-managed IT (P-11) | Plan it next; it needs a third note visibility and a wider member role | — |
| OD-6 | Approval and oversight of unattended AI work (P-13) | Extend the existing tool approval with an Approvals queue, in the AI suite | — |
| OD-7 | Split Procurement out of Inventory (D-06) | After WP-17 | — |
| OD-8 | Work roles as a feature of Rates or a module of their own (B-02) | A feature of Rates | WP-10b |
| OD-9 | WP-28b for the whole repository or only this pull request's modules | This pull request's modules first | — |
| OD-10 | Merge #1558 before or after these packages | After step 1. Steps 2 and 3 change records that are new (templates, licences, the project team, the charge target, work roles): done before the first release they need no migration | The base branch of every package |
| OD-11 | Build and test pull requests into the PSA branch | Add the branch to the filters of `pr_ci.yml` and `full_ci.yml`; until then a manual Full - CI run per package | — |
| OD-12 | Two-factor sign-in for every staff role and the `Staff` role, passkeys, and password rules to NIST SP 800-63B-4 (P-07, P-08, PN-1). Changes D-20 | Yes | Part of WP-07a |
| OD-13 | The task life cycle: which moves a task may make (A-05) | A table that allows reopening and skipping "In progress", as the board does today | Part of WP-08 |
| OD-14 | Whether time with no stage, or an unknown stage, is billable (B-03). Changes a golden result | Not billable, with new golden cases written by the maintainer | WP-10a |
| OD-15 | A change order needs the provider's approval and the customer's: in which order (SN-2) | The provider first; the customer decides an approved order | Assumed by WP-01 |
| OD-16 | The project page: top tabs, or the side list the account and staff pages use (A-03) | Keep the tabs now; one layout for every record page is a design decision of its own | Assumed by WP-08 |
| OD-17 | Expenses and estimates with no policy: a seeded default policy, or an auto-approve option in Approvals (B-04) | A seeded policy, the pattern time approval already uses | Assumed by WP-11 |
| OD-18 | Structured e-invoices (PN-3) | State in D-09 that the accounting package issues the legal invoice, or plan a format and a transmission provider in Invoicing | — |
| OD-19 | The home of Escalations, and whether Templates and Recurring become modules (C-06, C-07) | Escalations on Service Levels; Templates and Recurring as modules before the first release | WP-23 |
| OD-20 | The APIs and webhooks the plan promises and the code lacks (PN-7) | Build them in each owner with `MapModuleApi` and `AddWebhookEvent`, after step 2 | — |

## 3.9 Not planned here

These are new capabilities, not corrections. WP-00 records them in the plan's "Next" section, each with its home: P-14 to P-25 (licence reconciliation, revenue schedules, forecasting, covered time in the billing review, chat intake, the project risk log, a time-and-materials cap, a customer-facing assistant, documentation and credentials, business reviews, the distributor catalog, automatic payment on the portal) and PN-2, PN-4, PN-5, PN-6 and PN-8 (alert e-mail rules, the customer's purchase order number on invoices, true-up of counted quantities, an on-call escalation action, the account audience for articles).

Two recommendations of section 1.5 are recorded there too: a desk setting that posts a ticket's time when the ticket is solved (D-12), and acceptance criteria for the installable web app (D-24, D-27).

Also not planned: one contract for a site's default purchase currency (D-08, second half), moving `IProductCurrencyProvider` out of `Products.Core` (27 files in 11 projects; a plan of its own), a provider operation for bills in Accounting Sync, nested rows in the repeater, and the ten older "is it in use" guards.
