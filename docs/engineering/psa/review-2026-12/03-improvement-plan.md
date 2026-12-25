# 3. Improvement plan

Every finding of chapters 1 and 2 is assigned here to one work package. A package is one branch and one pull request against `ma/psa-platform-implementation-6c7235`, with a commit per finding.

## 3.1 Rules for every package

**Reuse.** The pull request says which step of the reuse ladder each change takes (use, extend, add the extension point to the owner, extract, keep private). A package never adds a helper, a record or a script that a building block already owns, and it updates `docs/engineering/building-blocks.md` when it adds or moves a concept.

**Tests, written first.**

| Kind | Where | When it is required |
| --- | --- | --- |
| Unit tests | `tests/CrestApps.OrchardCore.Tests/<Area>` | Always. A security fix starts with a test that fails on the current code and is named for what it prevents |
| Integration tests on a real database | `tests/CrestApps.OrchardCore.Psa.IntegrationTests` | Anything with a lock, an index, a migration, or a permission checked over HTTP |
| Architecture tests | `tests/CrestApps.OrchardCore.Tests/Architecture` | When a rule can be guarded (a new feature dependency, a forbidden reference, a pattern that must not come back) |
| Browser journeys | `tests/CrestApps.OrchardCore.Psa.PlaywrightTests` | Every package that adds or changes a screen: the main task end to end at desktop and phone width, ending with `PageAssert.NoFindings`, with screenshots |
| Record isolation probes | `tests/CrestApps.OrchardCore.Tests/Architecture/Isolation` | Every new way in to a record family |

The affected test classes are run before the pull request is opened, and the pull request lists what ran and what did not.

**User interface and experience.** A changed screen keeps the patterns the other modules use: `<admin-list>` in both layouts with search in the action bar and filters in the toolbar, form buttons in `action-bar-bottom`, the shared pickers instead of typed ids, `crestapps-repeater` for rows, a `<breadcrumb>`, sentence case, dates through `ILocalClock`, money through `IMoneyFormatter`. A front-end page is built for the CrestApps Theme with Bootstrap classes and variables, in light and dark mode. The pull request carries the UX checklist of `AGENTS.md` for each screen: the empty, loading, error and no-permission states, keyboard use and visible focus. A refactoring that moves code must leave every screen looking and behaving as before; the journey proves it.

**Data.** Migrations are additive and read old and new data side by side (D-19). A field that is replaced stays readable for one release.

**Documentation.** The module README, the page under `src/CrestApps.Docs/docs`, the changelog and, for a new extension point, a skill under `.agents/skills`.

## 3.2 Lanes

Two packages never change the same files at the same time. Each lane owns its projects; packages inside a lane run in order, and lanes run side by side. A package that must touch another lane's file does so with a one-line change, named in its specification.

| Lane | Owns | Packages, in order |
| --- | --- | --- |
| A Projects | `Projects`, `Projects.Core`, `Projects.Abstractions` | WP-01, WP-08, WP-24 |
| B Planning and boards | `ResourcePlanning.*`, `Boards.*` | WP-09, WP-25 |
| C Billing and expenses | Invoicing (estimates, billing), `Expenses.*` | WP-02, WP-11, WP-26 |
| D Rates and time | `Rates.*`, `TimeTracker.*`, `TimeTracker.Approvals` | WP-10, WP-20 |
| E Accounting sync | `AccountingSync.*`, `DataConnectors.*` | WP-03, WP-15, WP-19 |
| F Monitoring | `Integrations.Rmm.*`, `Webhooks.Core` | WP-04, WP-16 |
| G E-mail | `Omnichannel.Messaging.Email.*`, `Tickets.Email` | WP-05, WP-14 |
| H Inventory | `Inventory`, `Inventory.Core` | WP-06, WP-17 |
| I Sign-in, analytics and AI | Users (session policy), Approvals (decision links), the `Psa` recipe, `Psa.Analytics`, `AI.Suggestions.*` | WP-07, WP-21, WP-27 |
| J Tickets | `Tickets.*`, `Tickets.Changes`, `Tickets.Assets`, Service Levels | WP-12, WP-22, WP-23 |
| K Knowledge and assets | `KnowledgeBase`, `Assets.*`, record links | WP-13 |
| L PSA shell | `Psa`, `Psa.Portal`, Users (account home) | WP-18 |
| M Shared platform | `CrestApps.OrchardCore.Core`, `.Abstractions`, `.YesSql.Core` | WP-28, WP-29, WP-30 |
| Documents | `docs/` | WP-00 |

## 3.3 Waves

| Wave | Packages | What it does | Starts |
| --- | --- | --- | --- |
| 1 | WP-00 to WP-07 | Closes the security findings and corrects the documents | At once, in parallel |
| 2 | WP-08 to WP-18 | Removes the couplings and copies that stay inside one block | Each after the wave 1 package of its lane; lanes with none start at once |
| 3 | WP-19 to WP-27 | Extracts the shared blocks | Each after the wave 2 package of its lane |
| 4 | WP-28 to WP-30 | Repository-wide plumbing and the mechanical split of files | After the lanes are done, so they conflict with nothing |

Sizes: 3 packages are small, 20 are medium and 8 are large.

## 3.4 Wave 1: security and documents

### WP-00 Plan and catalog corrections (documents only) · S

- **Fixes:** P-01 to P-09 (text), P-26 to P-32, the stale text of D-06, X-09.
- **Changes:** `docs/engineering/psa/psa-platform-plan.md` (the corrections of chapter 1, a "Next" section that lists P-10 to P-25 with their homes, the decision link route added to section 16.4); `docs/engineering/building-blocks.md` (the work item row rewritten, the duplicated rows merged, the record scope row brought in line with the code).
- **Tests:** the documentation build (`npm run build` in `src/CrestApps.Docs` is not affected; the engineering documents are not part of the site), and a search that no product name was added.
- **Done when:** the catalog has no two rows for one concept, and the plan describes what is built.

### WP-01 Projects: posted references, time logging, change order decisions · M · lane A

- **Fixes:** S-08 (a), S-09, S-02 (a).
- **Changes:**
  - `Projects.Core` project handler: the account and the agreement must be viewable by the caller (`IRecordSource.CanViewAsync`), and the agreement must belong to the account. The API and the editor get the same refusal because both save through the manager.
  - `ProjectTaskTimeController`: require `TimeTrackerPermissions.TrackOwnTime`, a self-service stage, and that the caller is the task's assignee, on the project team or its manager.
  - `ChangeOrdersController` and `ChangeOrderApprovals`: the page does not decide while an approval request is pending, and never for the change order's author.
- **Tests:** unit tests for the three refusals; integration tests that post a project with another account's agreement through the editor and through `api/projects/v1` and expect a refusal; a browser journey that logs time as a team member, and shows the "decide it in Approvals" notice on a change order with a pending request, at both widths.
- **UX:** the refusals are validation messages on the field or a warning notice in sentence case; a viewer without the right to log time does not see the "Log time" button.
- **Done when:** a read-only viewer can't log time, a project can't point at an agreement of another account, and a change order with a policy is decided only in Approvals.

### WP-02 Estimates, expenses and billing: decisions and posted references · M · lane C

- **Fixes:** S-02 (b) and (c), S-06, S-08 (b), S-14 (posting rule), S-15 (margin reasons).
- **Changes:**
  - `EstimatesAdminController.DecideApproval`: refused while a request is pending.
  - `ExpenseReportApprovals`: override `CanceledAsync` so a withdrawn request returns the report to Draft.
  - `DefaultExpenseReportService.SaveItemAsync`: each referenced account, agreement and project must be viewable; titles are resolved only for references that passed.
  - Billing: "Unbilled charges" offers only approved items that a source made and needs `PostBilling`; a recurring plan bills only approved items.
  - A posting rule acts only while its saver is enabled and not locked out.
  - Margin reasons leave the "sent" notice and the history; they show only with the permission.
- **Tests:** unit tests per refusal; integration tests for the withdraw-then-approve path and for invoicing a pending item with `ManageInvoices` only; a browser journey for an estimate waiting for approval and an expense report with a withdrawn request.
- **UX:** the estimate and expense pages say where the decision is made and link to the approval request.
- **Done when:** no page decides past a pending request, and no item reaches an invoice without a reviewer or a posting rule.

### WP-03 Accounting Sync: the refresh token secret · S · lane E

- **Fixes:** S-10.
- **Changes:** the sync names its own secret (as `EmailOAuthConnection.SecretNameFor` does) instead of offering every text secret; the token URL and the API base must be https and on the provider's hosts, which each provider declares; the settings card loses the secret picker.
- **Tests:** unit tests that a token request to another host or over http is refused and that an existing secret of another name is never written; an integration test of the settings page.
- **UX:** the card shows "Connected" or "Not connected" and the provider's name instead of a secret name. Existing sites keep working: a secret that was picked before is copied to the generated name once, by a migration.
- **Done when:** no setting lets the sync read or overwrite a secret it did not create.

### WP-04 RMM: permissions and the webhook key · S · lane F

- **Fixes:** S-11.
- **Changes:** `ViewRmmAlerts` and `ManageRmmMappings`, both implied by `ManageIntegrations`; the webhook key is entered with `<secret-input>` and saved through the data connection's secret manager, only for a connection of the RMM connector and only with the permission to manage data connections.
- **Tests:** unit tests for the permission checks and for a posted data connection id of another connector; a browser journey of the connection editor.
- **UX:** the key field behaves like every other credential field (`StoredSecret`, "leave empty to keep").
- **Done when:** a service manager can read alerts without the integrations permission, and the editor can't write into another block's data connection.

### WP-05 E-mail intake: push endpoints, token destination, unauthenticated replies · M · lane G

- **Fixes:** S-07, S-12, S-13, S-14 (agents), X-16 (telemetry, URL).
- **Changes:**
  - Gmail push verifies the signed token (issuer, audience, signature) and both push endpoints queue the mailbox read through `IProviderWebhookInbox`; the Graph endpoint finds the subscription by id.
  - The Graph, Gmail and OAuth HTTP clients are registered with the egress guard.
  - XOAUTH2 is offered only to the provider's own hosts; changing the host, port, security or user of a connected address disconnects it.
  - A reply that fails the domain check becomes an unverified note that agents see with a warning, for a requester's address as for an agent's; threading by header matches only ids the site sent; an unconfirmed address is not a requester; a disabled agent's mail is not a reply.
  - The quarantine pruning task uses `BackgroundTaskTelemetry`; the push callback URL comes from `SiteUrlGenerator`.
- **Tests:** unit tests for token verification (wrong issuer, audience, signature, expired), host pinning and the reply rules; an integration test that a push is processed once after a restart; the e-mail-to-ticket journey extended with an unverified reply.
- **UX:** the unverified note uses the warning style the agent path already has; the address settings page explains why a changed host needs a new sign-in.
- **Done when:** a push that was not signed by the provider is refused, and a forged reply can't reopen a ticket as the requester.

### WP-06 Inventory: posted references, notices, the Assets upsert, literals · M · lane H

- **Fixes:** S-01 (four Inventory sites), S-08 (c), S-15 (cost), D-05, D-08.
- **Changes:** the notices use `H["{0}", error]`; the requisition handler checks the posted account and demand record; supplier and unit cost show only with their permission; `AssetDelivery` calls `IAssetDiscoveryService.UpsertAsync` (with the product and install date added to `DiscoveredAsset`) and Inventory drops its reference to `Assets.Core`; demand kinds, titles and links come from `IRecordDirectory`, the account search route from `AccountsConstants.RouteNames.Search`, the default currency from one contract.
- **Tests:** unit tests for the encoded notice (a title with markup), the reference checks and the cost columns; the existing serial delivery integration tests must pass unchanged on the shared upsert; the procurement journey.
- **UX:** nothing changes on screen except that cost columns are hidden without the permission.
- **Done when:** Inventory builds without `Assets.Core`, and a product title with markup is shown as text.

### WP-07 Sign-in baseline, decision links, sessions, analytics and AI limits · M · lane I

- **Fixes:** S-01 (Shipping, Tickets, Assets sites: one line each), S-03, S-16, S-17, S-18, S-19, P-07, P-08.
- **Changes:**
  - `RequireSignedInDecision` is on by default; a type that wants link-only decisions says so.
  - The PSA recipe: every staff role is in `RoleLoginSettings`; passkeys are turned on; Sales and Account Manager get the per-type permissions of accounts and contacts instead of `EditContent` and `PublishContent`.
  - The polling endpoints of Dispatch, Calendars, Messaging, Boards and Contact Center are marked `[NotUserActivity]`, with an architecture test that fails on an unmarked endpoint a script polls.
  - `ViewSiteWidePsaTrends` for the snapshot data set and trend; `ManagePsaInsights` for dismiss, handle and reopen.
  - AI Suggestions depends on Rate Limits and has a `RequestAISuggestions` permission; triage applied without a person never moves a ticket to another desk or sets the top priority.
- **Tests:** unit tests for each permission and for the triage limits; integration tests for the decision link of a change with and without sign-in and for the idle timeout with a polling page open; the PSA security integration tests extended for the recipe roles; a browser journey of the insights page as a viewer and as a manager.
- **UX:** a viewer sees insight cards without the dismiss and handle buttons; the decision link page asks to sign in and returns to the decision.
- **Done when:** a forwarded link alone decides nothing, an open dispatch board no longer keeps a session alive, and every staff role signs in with two factors.

## 3.5 Wave 2: couplings and copies inside one block

### WP-08 Projects structure · M · lane A · after WP-01

- **Fixes:** A-02, A-03, A-04, A-05, X-03 (projects), X-04 (change order label), X-16 (the test hook in `Projects.csproj`).
- **Changes:** the working timeline is built on `HoursScheduleEvaluator.GetDayStretches` and moves to Business Hours, with `IOpenHoursService.FindScheduleAsync`; the project page is built with `BuildDisplayAsync` and `PageSections`, each tab a placed shape, with a Boards section registered in a `[RequireFeatures]` startup; one task search on `ProjectTaskIndex` for the picker, the board and planning; three `TransitionTable` tables, the task table feeding the board source.
- **Tests:** the scheduler's golden networks must pass unchanged; new unit tests for an overnight window and a same-time window that pin Business Hours' answer; unit tests for the transition tables; a browser journey of the project page (every tab, a tab added by a test module) at both widths.
- **UX:** the page looks as before; tabs keep their order and labels; the task picker finds a task beyond the first 200.
- **Done when:** another module can add a tab to the project page, and Projects has no working-time math of its own.

### WP-09 Resource Planning without Workforce; Boards navigation · M · lane B

- **Fixes:** A-01, A-07, A-08, A-10.
- **Changes:** the Workforce shift source moves to a `[RequireFeatures(Workforce)]` startup; the capacity source kind becomes a string each source registers with its label; the feature depends on Staff, Business Hours and Calendars; Calendars exposes one absence query for a set of users and a range, and Workforce batch queries by worker; the planning grid's types are renamed; Boards adds one navigation provider that places each source's shared and pinned boards under the source's menu and lists boards by index.
- **Tests:** a feature activation test that turns Resource Planning on without Workforce; capacity unit tests with and without the Workforce source; an architecture test that `ResourcePlanning.Core` does not reference Workforce; the planning board journey; a journey that pins a task board and finds it under Projects.
- **UX:** the capacity profile's source picker lists what is registered; without Workforce it offers the contract hours and the business hours only, with a hint.
- **Done when:** a site can plan capacity from business hours and calendars alone.

### WP-10 Work roles feature, Rates without Staff, one billable rule, shared time helpers · M · lane D

- **Fixes:** B-02, B-03, B-09, X-05 (helper and Time Tracker callers), X-15 (helper; Rates and Time Tracker callers).
- **Changes:** a `Rates.WorkRoles` feature (catalog, pages, picker) with no dependency on Staff or Time Tracker; Rates depends on it; the Staff cost source (`IRateCostSource`), the staff card and the time-entry defaults move to a `[RequireFeatures(Staff)]` startup; Projects and Resource Planning depend on the Work Roles feature (one manifest line each); one stage classifier in Time Tracker with well-known category codes; the currency catalog and select list move beside `CurrencyScale`; `TimeEntry.Minutes` with one rounding; `CalendarTime.DayOf`.
- **Tests:** a feature activation test for Work Roles alone and for Projects without Staff; unit tests that pin the classifier for a known, an unknown and a disabled stage, and the rounding of minutes at the half; the rates and time approval golden fixtures must pass unchanged; a journey of the work roles and rate card pages.
- **UX:** Work roles and rate cards stay under Content > Rates; nothing moves for a site that has everything on.
- **Done when:** the four places that asked "is this billable" call one method and agree.

### WP-11 Approvals required for expenses and estimates · M · lane C · after WP-02

- **Fixes:** B-04 (expenses, estimates), X-03 (expenses), X-04 (two labels), X-10 (expenses, estimates), X-11 (expenses, billing review, the id helper).
- **Changes:** Expenses and Estimates depend on Approvals; the private decision paths are removed, and one shared guard beside `IApprovalRequestManager` replaces the per-page checks of WP-01 and WP-02; who decided is read from the approval request and history is written to Timeline; the old fields stay readable; expense states on a `TransitionTable`; the services use `LockedChanges.ChangeLockedAsync`; one deterministic id helper.
- **Tests:** unit tests for the transition table and the guard; an integration test that a site with no policy still approves at once; a migration test that an expense report decided before the change still shows who decided; the expense and quote journeys.
- **UX:** the approval panel on the expense report and the estimate is the Approvals module's own, so the two look like every other approved record.
- **Done when:** neither record keeps "decided by" fields of its own for new decisions.

### WP-12 Tickets structure · M · lane J

- **Fixes:** C-01, C-03, C-04 (Tickets), C-07 (Escalations as a feature), S-05.
- **Changes:** one link reader used by the problem observer, the assets panel and every list; the upgrade page names the release that removes `TicketLinkIndex` and the mirror; a standard change is a ticket template with a driver for the change fields, and a template takes effect only after its own approval; `IChangeService`, `IChangeObserver` and `ITicketEmailObserver` move to `Tickets.Abstractions`; Escalations gets a feature of its own, turned on by a migration for sites that have chains.
- **Tests:** unit tests for the link reader in both states and for the template approval; an integration test that an existing site keeps its chains after the upgrade; the change journey with a standard change.
- **UX:** standard changes are picked where ticket templates are picked; the Changes pages keep their layout.
- **Done when:** one person can't schedule a change without the board, and no module reads `TicketLinkIndex` directly.

### WP-13 Knowledge base and assets · M · lane K

- **Fixes:** S-04, S-20, C-04 (Knowledge Base), C-05, C-09, C-10, E-09, X-13 (article owner picker), X-16 (feature id).
- **Changes:** `KnowledgeBase.Abstractions` with the life cycle contracts and the feature id; an article's approval refuses when the content changed since the request; review reminders and asset warranty and expiry notices become follow-up kinds; licences get a record source and an "installed on" link kind, with an additive migration from `AssetIds`; the record link store gets filtered, paged list and count methods and an optional "can link" rule per kind; record links become a feature of their own inside Resources.
- **Tests:** unit tests for the changed-content refusal and the follow-up schedules; integration tests for the licence migration and for paging links; an isolation probe for licence links; a journey of the article life cycle and the licence page.
- **UX:** reminders arrive as they did; the licence page lists installs with the shared record links card.
- **Done when:** no private "reminded once" field is left, and an approved article is the text that was reviewed.

### WP-14 Open inbound e-mail sources · M · lane G · after WP-05

- **Fixes:** C-08.
- **Changes:** `IEmailInboundSource` is keyed by a string name; the settings page, the rule and the drivers list the registered sources, each with its own editor shape; the stored enum value is read as the name.
- **Tests:** unit tests with a test source registered by a test module; an integration test that an address saved before the change still reads; the address settings journey.
- **UX:** the source picker and its fields look as before.
- **Done when:** a new inbound source needs no change in the channel's views.

### WP-15 Accounting Sync: entry handlers, the shared runner, a provider base · M · lane E · after WP-03

- **Fixes:** D-02, D-03.
- **Changes:** `IAccountingSyncEntryHandler` with `AddAccountingSyncEntryHandler<T>()`; the invoice, credit note and void handlers move to a `[RequireFeatures]` startup; the processor runs on `AddLeasedWorkRunner` after the runner gets completion and dead-letter hooks; `AccountingProviderBase` holds what the two providers repeat.
- **Tests:** the accounting sync integration tests must pass unchanged; unit tests for a handler a test registers and for the runner hooks.
- **UX:** none.
- **Done when:** another module can sync a kind of entry without changing Accounting Sync.

### WP-16 Monitoring alerts: the ticket bridge, a provider module, one webhook receiver · L · lane F · after WP-04

- **Fixes:** D-04 (without the rename), D-07.
- **Changes:** the base keeps the alert registry; "an alert opens and solves a ticket", the desk fields and their editor card move to a `[RequireFeatures(Tickets)]` startup with a display driver; NinjaOne moves to its own module; `MapProviderWebhook` in `Webhooks.Core` replaces the receive code of Accounting Sync, RMM, Plaid and Mailchimp.
- **Tests:** a feature activation test for the base without Tickets; the RMM integration tests unchanged; unit tests for the receiver (body cap, bad signature, replay); the connection editor journey.
- **UX:** the connection editor shows the ticket card only when Tickets is on.
- **Done when:** the alert block runs without Tickets, and the four receivers share one code path.

### WP-17 `Inventory.Abstractions` · M · lane H · after WP-06

- **Fixes:** D-06 (first half).
- **Changes:** the contracts and models other modules read move to `Inventory.Abstractions`; Work Orders, Dispatch, Point of Sale and Assets reference it instead of `Inventory.Core`; the public API baselines are updated.
- **Tests:** the layering and public API tests; the Inventory suites unchanged.
- **UX:** none.
- **Done when:** no module references `Inventory.Core` only for a contract.

### WP-18 The portal on the account home; a setup guide block · M · lane L

- **Fixes:** E-03, E-04, X-16 (PSA literals).
- **Changes:** Users' account home gets a tile description and an "account administrators only" flag; each owner registers its own entry (requests, agreements, invoices, projects, help); the customer approvals page and "share requests with my organization" move to Tickets Portal; `/portal` redirects to the account home; a setup-guide block (a step contract and a guide name) that Commerce, field service and PSA register steps with.
- **Tests:** unit tests for tile visibility by role and feature; the portal isolation probes moved with their pages; a journey of the account home as a portal user and as a portal administrator, in the CrestApps Theme, light and dark, at both widths; a journey of the PSA setup guide.
- **UX:** one customer home for every product, in the layout the store's account pages use; the tiles keep their order and wording.
- **Done when:** `Psa.Portal` holds no page of its own, and the three setup guides are one.

## 3.6 Wave 3: shared blocks

### WP-19 OAuth for outside APIs in Data Connectors · L · lane E · after WP-14, WP-15, WP-16

- **Fixes:** D-01.
- **Changes:** one public token service (client credentials; refresh token with rotation under a lock, kept in Secrets; authorization code with PKCE) and one guarded HTTP client for a data connection; Accounting Sync, the e-mail channel and NinjaOne use it; Accounting Sync gets a "Connect" button.
- **Tests:** unit tests for each grant, rotation under concurrency and the single network policy; the mailbox sign-in and accounting integration tests unchanged; a journey of "Connect" against a test authorization server.
- **UX:** "Connect" and "Disconnect" look and read the same for a mailbox and an accounting package.
- **Done when:** the repository has one OAuth client.

### WP-20 Time approval and time billing · L · lane D · after WP-10, WP-11

- **Fixes:** B-01, B-04 (time), B-05, B-06, B-07, E-06, S-02 (d), X-03, X-05, X-10 and X-11 (time).
- **Changes:** a "Time billing" feature (rate snapshots, posting, the invoice editor's time card priced by the resolver) apart from Time Approval; the services move to `TimeTracker.Core`; Rates and Time Approval add their fields to the entry through drivers; Work Orders registers its billing rule; `AddRateScope(kind, recordKind, order)` over record sources; the default approval period is a Time Approval setting; a Workforce timesheet approval decides the period through Approvals.
- **Tests:** the time and month-end golden fixtures unchanged; a feature activation test for Time Approval without Rates; unit tests for the timesheet path; the time approval journey.
- **UX:** the entries page and the approval pages look as before.
- **Done when:** a site can approve time without rate cards, and time reaches an invoice one way.

### WP-21 Insights block; KPIs to their owners · L · lane I · after WP-07

- **Fixes:** E-01, E-02, E-05, E-07, X-15 (analytics).
- **Changes:** an Insights block with open kinds and an owner-registered detector; Tickets and Agreements register theirs; the widget is defined through Reports; each owner publishes its KPI report with name constants; the loader filters by period in the query; `Psa.Analytics` keeps the cross-block KPIs.
- **Tests:** the KPI golden fixtures unchanged; a benchmark that the KPI report no longer reads whole history; the insights journey.
- **UX:** the reports keep their names, places and figures.
- **Done when:** a product without PSA can show a ticket KPI and an insight card.

### WP-22 A recurring-schedule block · L · lane J · after WP-12

- **Fixes:** C-02, C-07 (Templates and Recurring as modules), X-15 (tickets).
- **Changes:** a schedule record, a due index, a once-per-occurrence run and a handler per kind, beside Calendars; recurring tickets move first; Work Orders' schedules and Invoicing's recurring plans follow in their own pull requests, each with a dual read.
- **Tests:** unit tests for daylight-saving changes, lead days, the end rule and catch-up; an integration test that a schedule runs once across two nodes; the recurring ticket journey.
- **Done when:** recurring tickets hold no scheduling code of their own.

### WP-23 Escalation chains on Service Levels · L · lane J · after WP-22

- **Fixes:** C-06.
- **Changes:** chains keyed by subject kind with open action kinds in Service Levels; Tickets registers its actions; an additive migration for existing chains.
- **Tests:** unit tests for the chain evaluator; an integration test with a work order subject; the escalation journey.
- **Done when:** a work order can have an escalation chain without new code in Tickets.

### WP-24 One record team, in Staff · M · lane A · after WP-08

- **Fixes:** A-06, X-10 (projects, allocations).
- **Changes:** a record-team value type, index and resolver in Staff; Accounts and Projects use it; an additive migration from `ProjectMember.UserId`; user ids with display names where login names were stored.
- **Tests:** the migration on a fixture with users and staff without users; the access review source; the project team journey.
- **Done when:** a staff member without a user can be on a project.

### WP-25 Shared admin pieces · M · lane B · after WP-08, WP-09

- **Fixes:** A-09, X-02, X-13 (repeater options, simulation pickers).
- **Changes:** an entry-authorization hook on `CatalogAdminController<T>`, and the five scoped controllers move onto it; shared Index, Create and Edit views for the base controller; `data-repeater-max` and picker start-up in `repeater.js`; Resource Planning and Service Levels use `IOpenHoursService.FindScheduleAsync`.
- **Tests:** unit tests for the hook; the JavaScript tests for the repeater; journeys of two catalog pages and one scoped page before and after, compared by screenshot.
- **Done when:** a catalog page needs no view of its own unless it differs.

### WP-26 Expense items on drivers; one charge target · L · lane C · after WP-11

- **Fixes:** B-08.
- **Changes:** the item editor through `IDisplayManager<ExpenseItem>`; Projects and Agreements add their pickers; one charge-target value and one resolver of the billed party shared by Rates, Expenses, time posting and `BillableItem`.
- **Tests:** the expense golden fixture unchanged; unit tests for the resolver; the expense journey.

### WP-27 Suggestion pages on drivers · M · lane I · after WP-21

- **Fixes:** E-08, X-03 (suggestions).
- **Changes:** display and edit through `IDisplayManager<AISuggestion>` with a driver per kind; a structured suggestion can be edited before it is accepted.
- **Tests:** unit tests per kind; the suggestions journey.

## 3.7 Wave 4: repository-wide

### WP-28 Workflow plumbing · L

- **Fixes:** X-01.
- **Changes:** a shared workflows library (deferred trigger, event activity without settings, task base with one display driver, `CatalogChangedWorkflowHandler<T>`, one generic event view, a registration that supplies the schema); the modules this pull request added move onto it; a catalog row and a skill.
- **Tests:** the workflow activity architecture tests; one integration test per moved module that its events still fire; a journey that adds each kind of activity in the workflow editor.

### WP-29 Record scope, record usage and the audit recorder · M

- **Fixes:** X-06, X-07, X-08.

### WP-30 One public type per file; small helpers · M

- **Fixes:** X-12, X-14.
- **Changes:** mechanical; no behavior changes; a ratchet test that the count only shrinks.

## 3.8 Decisions for the maintainer

These change an approved decision, a public name or the size of the program, so no package implements them until the maintainer has decided.

| # | Decision | Recommendation |
| --- | --- | --- |
| OD-1 | Rename `Integrations.Rmm` to a neutral monitoring block (D-04) | Rename before the first release, while no site depends on the feature id |
| OD-2 | Keep record links in Resources and the solution-wide `Abstractions` (D-15), or give them a block of their own (E-09) | Keep the placement, add the feature (WP-13) |
| OD-3 | Add a money value type beside `CurrencyScale` (X-04) | Yes, in its own plan: 49 properties in this pull request alone pair a decimal with a currency string |
| OD-4 | A billing override on a time entry, and moving a charge before posting (P-10, P-12); both change approved decisions of the ticket time plan | Yes to both, as audited, permissioned commands; the stage stays the default |
| OD-5 | Co-managed IT (P-11) | Plan it next; it is the largest gap against the leading products |
| OD-6 | Autonomy tiers for AI tools (P-13) | Plan it in the AI suite, not in PSA |
| OD-7 | Split Procurement out of Inventory (D-06, second half) | After WP-17 |
| OD-8 | Move work roles to a module of their own, or keep them as a feature of Rates (B-02) | Keep the feature until a second pricing-free consumer ships |
| OD-9 | Do WP-28 for the whole repository or only for the modules of this pull request | The modules of this pull request first |
| OD-10 | Merge #1558 before or after these packages | Wave 1 before the merge; waves 2 to 4 may follow it |

## 3.9 Not planned here

P-14 to P-25 (licence reconciliation, revenue schedules, forecasting, covered time in the billing review, chat intake, the project risk log, a time-and-materials cap, a customer-facing assistant, documentation and credentials, business reviews, the distributor catalog, automatic payment on the portal) are recorded in the plan's "Next" section by WP-00, each with its home. They are new capabilities, not corrections.
