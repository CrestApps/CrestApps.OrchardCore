# 4. Second review and the agreed result

The first review (chapters 1 to 3) was checked by a second, independent review before any work package starts. This chapter records what the second review found, what the first reviewer re-opened in the code to settle each difference, and the result both agree on. Chapters 1 to 3 are corrected to match; a finding marked ◆ there is changed by this chapter.

## 4.1 Method

- Six reviewers, on a different model from the first review, each took one part: the security findings, the delivery and money findings (A, B), the service desk and integration findings (C, D), the PSA modules and the cross-cutting findings (E, X), the plan against the industry (P), and the improvement plan itself.
- Each was told to refute a finding, not to agree with it: open every cited line, look for a check elsewhere, confirm the "use instead" helper exists and fits, confirm the code is new in the pull request, re-count the numbers, and judge whether the proposed change is the smallest one that reuses an existing block.
- The first reviewer then re-opened the code for every correction that changes a fix, a severity or a package. Those are marked **✔**. A row without the mark is the second review's reading alone.
- Nothing was built or run by either review. Findings that describe a race or a wrong figure were read, not reproduced.
- Weaknesses found in code that is already on `main` are not listed; they go to the maintainers privately.

## 4.2 Result in numbers

| Part | Findings | Confirmed | Confirmed in part | Not confirmed | New findings |
| --- | --- | --- | --- | --- | --- |
| Security (S) | 20 | 16 | 4 | 0 | 4 |
| Projects, planning, rates, time, expenses (A, B, six X) | 25 | 15 | 10 | 0 | 3 |
| Service desk, e-mail, assets, integrations (C, D) | 18 | 8 | 10 | 0 | 5 |
| PSA modules, portal, AI, cross-cutting (E, ten X) | 19 | 7 | 12 | 0 | 10 |
| The plan against the industry (P) | 32 | 18 | 13 | 1 | 10 |
| **All** | **114** | **64** | **49** | **1** | **32** |

One new finding was reported by two reviewers (the portal decision on a change order), so 31 are distinct. The improvement plan was audited apart: 15 problems (4.6).

**What this means.** No finding of the implementation review was refuted, and one of the plan review was (P-27). The direction of the first review holds. Its details did not always: in 49 findings a fact, a count or the proposed fix was wrong or too large, and four proposed fixes would have broken something that works (B-04, D-05, S-06, S-10). The second review also found what the first did not look for: wrong figures in the KPI reports, a wrong result in time posting, and four more security weaknesses.

## 4.3 Corrections to the findings

### Security

| # | Correction | Agreed |
| --- | --- | --- |
| S-01 ✔ | Eight lines in seven controllers, not seven lines. The Assets line carries fixed text today. The notifier extension and the lint test were in no package | All eight lines, the extension and the lint test go to one package (WP-06) |
| S-02 ✔ | All four hold. Refusing the page while a request is pending is not enough: withdrawing the request reopens the page decision for change orders and estimates too (SN-1), and the portal and a workflow task decide a change order past the request (SN-2) | The guard lives in each record's service, not its page. A withdrawn request returns the record to Draft |
| S-03 | The plan says only money types ask for sign-in, so a new default changes an approved decision | Set the flag on the two types; treat a kind with no registered type as needing sign-in (SN-4) |
| S-04 | The version id can stay the same when a draft is edited in place, and asking for approval itself saves the article | Compare a hash of the content, as estimates compare the offer |
| S-05 | It does not follow from C-03: ticket templates have no approval state. The template's plan fields are also saved without `ManageChanges` | Fix alone and first: only an approved change, or an approver who did not write it, makes a template; editing a template needs the same right; its approval lapses when its plan changes |
| S-06 ✔ | The finding holds. The fix would stop billing: review state is new, so charges entered by hand and charges from before the upgrade are all pending | Require approval only for items a source made; hand-entered charges stay billable without `PostBilling` |
| S-08 | All three hold. A check inside a catalog handler also runs for workflow tasks, recipes and quote conversion, where there is no caller. Accounts are content items, so the check must also test the type. The recipe's Project Manager can view no agreement | The view check goes in the editor and the API, for changed values only; "the agreement belongs to the account" stays in the handler; the recipe grants the view |
| S-10 ✔ | Sending a secret to a chosen host also needs the right to manage data connections. The fix left no way to enter the first refresh token, which is obtained outside the site | A generated secret name with a write-only field for the first token; provider hosts fixed, sandbox hosts included; no migration (the module is on no released site) |
| S-11 | Low, not Medium: only the RMM key slot of a connection can be written, by someone who already holds a security-critical permission | Severity changed. Write the key only after the connection validates |
| S-12 | A forged push injects nothing; it names a mailbox that the site then reads with its own sign-in. The real exposure is that the site's inbound key sits in the provider's push settings. Issuer, audience and signature are not enough: any service account can ask for a token with that audience | Also check the token's service account, which needs two settings; take the key out of the push URL once the token is checked |
| S-13 | Matching only ids the site sent would turn a customer's reply to their own first message into a new ticket | Keep inbound ids when the sender matches; only the requester, participants and people of the account write public replies |
| S-15 | The notice is the refusal to send an estimate that needs approval, not a "sent" notice. A requester can also post a new unit cost | Cost behind `ManageRequisitions`; a posted cost without it is ignored |
| S-16 | Medium, not Low: a default role can change and publish any public page. The recipe defines no contact type to grant by name | Severity changed |
| S-17 | Not "forever": the absolute limit (12 hours in the recipe) still ends the session. Two more polling pages exist (adherence, activity completion) | Wording changed; the list of endpoints grows |
| S-18 | Worse than stated: a person who sees only some reasons of a card dismisses the whole card | Managing a card requires seeing every reason |
| S-20 | Every user path adds its own right, so it is not a weakness today | A design point, moved out of the security list to the record link package |

### Projects, planning, rates, time and expenses

| # | Correction | Agreed |
| --- | --- | --- |
| A-01 | Workforce also brings Teams, Skills and Calendars, which the planning board needs. There is no business hours source: the kinds are automatic, contract, shift pattern and Workforce shifts | Declare Staff, Business Hours, Calendars, Teams and Skills. Without Workforce a site plans from contract hours or a shift pattern |
| A-02 | The timeline has one consumer, so there is nothing to extract | Answer the day's windows from `HoursScheduleEvaluator.GetDayStretches` and keep the timeline in `Projects.Core` |
| A-03 ✔ | `PageSections` draws a side list and renders every section on each load; the project page has top tabs and loads one. The proposed change would not "look as before" | Register tabs by name and order, keep server-side tabs, let drivers add content per tab. Whether the page later takes the account page's side list is a decision (OD-16) |
| A-05 | The plan gives the task life cycle one line and does not say which moves are allowed; a table will refuse moves the board allows today | Decide the table first (OD-13) |
| A-06 | Wider: the task assignee and the manager are user ids too, and the member index drives access | The package covers all three and is an access change, with isolation probes |
| A-09 ✔ | The base already has per-record hooks (delete, validate, saved, a view permission). Tasks, change orders and allocations save through services with locks and return to a parent page | Add save and redirect hooks and move the two that fit; the other three stay hand-written |
| B-01 | Moving the services into `TimeTracker.Core` would pull Approvals, Rates and Invoicing contracts into the base Time Tracker module | A `TimeTracker.Approvals.Core` project |
| B-02 | Only Projects, Time Approval and PSA depend on Rates; the others use it optionally. The resolver also reads a person's default work role from Staff | Resource Planning gets no new dependency. The staff work role card belongs to Work Roles. A seam for the default role as well as the cost |
| B-03 | Unifying changes at least one result, which the golden fixtures pin | Decide the answer for "no stage" and "unknown stage" first (OD-14) |
| B-04 ✔ | The fix rested on a false claim. No policy approves by itself, every stage needs an approver, and a request with no matching policy is refused. Removing the private paths would strand reports and estimates on a site with no policy | Seed a default policy per type, as time approval does, and create requests for records already waiting |
| B-05 | Posting already bills approved time; offering it on the card too would bill it twice | With Time Billing on, hide the card |
| B-06 | `WorkRoleId` and `ApprovalState` are index columns the entries page filters on | Keep those two on the entry; the Work Orders rule must also cover agreement usage |
| B-07 ✔ | `RateRequest.Scopes` and `AddRateScope` already exist. Record sources need a user and do not fit the party scope | Remove only the typed properties and constants. Small |
| B-09 ✔ | `CurrencyCodes.All` already exists in the base `Abstractions`; the Products list is the site's managed currencies. Projects is affected too | Fall back to `CurrencyCodes.All`. Moving the interface is its own plan, since 27 files in 11 projects use it |
| X-03 | Requisition status is computed from lines and article state from publish events; a table does not fit them | Tables for projects, change orders, expenses, time approval and suggestions only |
| X-04 | Expense limits are in the base currency and a posting rule has no currency at all (ABN-2) | Format the change order label; the other two wait for their currency |
| X-05 | Time approval does round, on the total, to even. The invoice time card is a fourth way. Counts: 59 in 32 files, not 69 in 39 | The helper covers the time card too |
| X-11 | It is a correctness fault, not only a copy (ABN-1). The id helper must be called with one string, or ids change and time posts twice | The lock fix moves to the first step |
| X-15 | Six places, not seven; `CalendarTime.ToLocal` exists and is the common idiom | Tidying, small |

### Service desk, e-mail, assets and integrations

| # | Correction | Agreed |
| --- | --- | --- |
| C-01 ✔ | The problem observer reads through the link reader; only tests call the overload on the old index. Every read that chooses a store already goes through one reader | Nothing to rewire. Fix the writers that skip the mirror and report a failed copy (CDN-2, CDN-3); delete nothing yet |
| C-02 | The three runners differ: only recurring tickets have lead days, an end rule, skip-if-open and catch-up; Work Orders has no schedule record | Share the occurrence math beside `RecurrenceExpander` in Calendars, used by all three. The run loops stay. Medium, not large |
| C-03 | Ticket templates keep only content field values and drop part editors, so change fields would be lost | Needs a template driver that stores them, a hook when a template is applied, and a dependency on Ticket Templates |
| C-05 | Follow-ups drop negative offsets, so the anchor is "end date minus lead days"; every path that writes a date must schedule; existing assets need a backfill | Listed in the package |
| C-07 | Most of the size was on `main` already (476 of 596 files) | Do not give Escalations a feature and then move it; decide its home once (OD-19) |
| C-08 | Some cited lines list OAuth providers. Source names are `graph` and `gmail`, not the stored values, and the property is a public type on `main` | Keep the enum, add one value `Push` and a source name, map the two stored values when settings are read |
| C-09 | An "installed on" link kind already exists | Reuse it; keep the seat limit, counted under a lock |
| C-10 ✔ | A kind filter and whole-table paging exist. The larger problem was missed (CDN-1) | Fix the indexes first |
| D-01 | Only the Data Connectors client is on `main`; revocation handling differs per caller | Do the small part now (the existing client-credentials code made public for NinjaOne, a lock on the e-mail refresh). "Connect" for accounting is a new feature |
| D-02 | Not invoice-only: it also imports payments and releases deferred revenue. A handler does not let a module sync bills, because the provider contract has documents and journals only | Handlers for all five kinds; a new provider operation is separate |
| D-03 | `Escape` differs per provider. The runner needs three additions, not two (an update on completion, a dead-letter hook, a counted retry) | As corrected |
| D-04 | The provider contract is device-shaped (organizations, devices with serial number and operating system). Accounts stays a dependency | Split out Tickets only; do not rename on the ground that the block is generic (OD-1) |
| D-05 ✔ | `UpsertAsync` overwrites the name, serial number, status and stage; delivery changes only the owner. The service is registered only by the Discovery feature. A second use keeps `Assets.Core` referenced | A public "find or adopt" on the Assets service; delivery keeps its write rules. After SN-3 |
| D-06 ✔ | The moved types are stored documents on `main`, so a new assembly changes their stored type name | Keep the name with `[SimplifiedTypeName]`, or move interfaces only. Not mechanical |
| D-07 | Only "accept, map the status, dispatch after the response" is common to the four receivers | One helper for that tail; each endpoint keeps its own checks. Small |

### The PSA modules, the portal, AI and the cross-cutting findings

| # | Correction | Agreed |
| --- | --- | --- |
| E-01 | Only the card store and life cycle are generic. The "at risk" card joins reasons from five owners, so Agreements cannot register it | The block takes reason contributors from several owners and merges them by kind and subject; or only the store moves |
| E-02 | Backlog, unbilled work, receivables and recurring revenue are balances: old open records must stay when a period is pushed into a query. The catalog gives three of these KPIs to `ProfessionalServices.Analytics` | Fix the wrong figures first (4.4); the catalog row changes with the move |
| E-03 | No flag in Users: an account menu provider can hide its own item. The account tile has no description. Tickets Portal does not depend on Accounts | A `[RequireFeatures]` startup in Tickets Portal; the banner, descriptions and admin-only tiles are listed as work, not assumed |
| E-04 | The fourth guide, not the third (Workforce and Dispatch share one) | `IStoreSetupStep` with a guide name and a state for a feature that is off |
| E-07 | The unused KPIs are documented as waiting for data and have golden cases | Delete with the fixture owner's agreement, or keep |
| E-09 | A feature could be off only on a site with none of the five modules that use record links | No package; stays a decision (OD-2) |
| X-01 ✔ | `DeferredWork.Add` is on `main`, in the catalog, and already triggers workflows in seven files | Build the trigger on it. The library is added early; modules move last |
| X-02 ✔ | A shared list partial already exists in Contact Center, used by six pages. `CrestApps.OrchardCore.Core` has no Razor support | Extract that partial into `Resources`, with a parent breadcrumb and browser search as options |
| X-06 ✔ | `SourceAccessScope` is already "all, none, or these" | Use it; add only the query filter helper |
| X-07 | `Core` has no Audit Trail reference and 159 projects reference it | A small `AuditTrail.Core` |
| X-09 | Catalog row 262 is false; the duplicate "printing a check" row was on `main` | Delete row 262 and correct row 267 |
| X-12 ✔ | `Str.Truncate` turns null into an empty string | Use `StringTruncation.Truncate`, which exists in the base `Abstractions` |
| X-13 | Both typed-id inputs are fallbacks for a picker that is not registered; the article owner already has a picker | Drop that half |
| X-14 ✔ | The "largest" file counts include internal types (`ExpensesWorkflows.cs`: 36 types, 17 public). The whole pull request has about 315 files with extra public types, not 63 | One scope and one measure; the split is large |

Three claims of "built well" and "checked, no finding" were also tested and corrected: the approval period has three sources, not one owner; the RMM webhook uses a shared key header and its body is not signed; amounts go through `CurrencyScale`, but unit prices and percentages use `Math.Round` in several places ✔.

### The plan against the industry

| # | Correction | Agreed |
| --- | --- | --- |
| Verdict | "As documented in 2024" is wrong: the plan is dated November 2026 and cites a 2026 release. "Out of date" is wrong for the session limits | See P-08 |
| P-02 | The plan is not assistive only; it has agent protocols both ways and an agentic operations row | Narrow to approval, oversight and marking of unattended agent work |
| P-04 | Section 3 has no templates row; the figure is only in section 21 | Fix the two mismatches |
| P-05 | ITIL 4 still runs beside version 5; EIA-748 has a revision E | Cite both |
| P-06 | "Accessibility audit" is in section 22. The accessibility page is a scripted subset with manual checks not done | Name WCAG 2.2 AA and keep the manual checks as open work |
| P-07 | The reason was overstated: the agent sees team tickets, the technician assigned ones, Sales none, and no recipe role views assets. The guidance still supports the change. A custom staff role is exempt too | Correct the reason; add the `Staff` role to the list. It changes D-20, so it is a decision (OD-12) |
| P-08 | 30 minutes and 12 hours are stricter than revision 4 (1 hour, 24 hours). Only the citation is old | Reworded throughout. The passkey option stands |
| P-10 | True for covered time only; a reviewer can zero the price of uncovered time | The override must say whether the time still draws the allowance |
| P-13 | Per-call tool approval, profiles that skip it, and an `AutoApplied` mark on a suggestion already exist | Extend the existing approval with an Approvals queue for unattended runs; no second tier model |
| P-16 | A weighted pipeline report and a recurring-charge forecast are on `main` | Join them; take demand from estimate labor lines, which carry a work role |
| P-20 | A cap is not an entitlement kind: past a cap nothing is billed | The cap goes on the billing terms or the project budget, applied at posting |
| P-21 | The ticket tools need staff permissions, so it is not "use as is" | New portal-safe tools scoped by party; the assistant says it is AI |
| P-24 | No purchase order transmitter exists, though the plan names one | Add it with the catalog source |
| P-27 ✔ | **Not confirmed.** The plan says Templates and Recurring are features of the Tickets module and escalation is inside existing features; the code does that | Withdrawn. C-07 stands as a design point |
| P-29 | The catalog says "a provider feature per tool", which matches the code | Decide once and make the plan and the catalog agree |
| P-30 | The quoted words are not in the plan; M11 names staff ids for the manager and assignee | Quote M11 correctly |
| P-32 ✔ | #1378 holds two files, not 39 | Count fixed |

## 4.4 Findings added by the second review

### Security, in code the pull request adds

| # | Severity | Finding | Evidence | Fix | Package |
| --- | --- | --- | --- | --- | --- |
| SN-1 ✔ | Medium | **Withdrawing a request reopens the page decision.** The change order handler has no cancel step, so the order stays Submitted. The estimate handler turns a cancel into a rejection, which the service refuses without a reason, so the estimate stays pending with no request | `M/Projects/ChangeOrders/ChangeOrderApprovals.cs:22-70`; `M/Invoicing/Estimates/EstimateApprovals.cs:61-62,127-139` | Both handlers return the record to Draft on cancel, after checking status and version | WP-01, WP-02a |
| SN-2 ✔ | Medium | **A customer can approve a change order while the provider's own approval is pending.** The portal decides any Submitted order for a billing member; the budget line is added and the internal request is withdrawn. A workflow task does the same | `C/Projects/Services/ProjectPortalService.cs:113-142`; `M/Projects/Workflows/ProjectBudgetActivities.cs:209-224` | The pending guard goes in the change order service. The order of the two approvals is a decision (OD-15) | WP-01 |
| SN-3 ✔ | Medium | **Asset discovery can move another customer's asset.** A new device takes over the one asset with the same serial number, whoever owns it, then writes the device's account as owner | `C/Assets/Services/AssetDiscoveryService.cs:67,118-133,166` | Match by serial only when the owner is the same or none and the maker agrees | WP-34 |
| SN-4 ✔ | Medium | **An approval kind with no registered type decides by e-mailed link alone.** The "Request approval" workflow task accepts any kind, with an amount | `C/Approvals/Services/ApprovalDecisionLinks.cs:113-114`; `M/Approvals/Workflows/ApprovalTasks.cs:173-185` | An unknown kind needs sign-in | WP-07a |
| ABN-1 ✔ | Medium | **A locked change works on a copy read before the lock.** Time approval and expense decisions read, lock and read again; the session returns the tracked copy, so an approve can overwrite a reject or a recall made at the same moment. The shared lock helper's own comment describes this mistake. Read, not reproduced | `M/TimeTracker.Approvals/Services/TimeApprovalService.cs:236-250,295-309,328-342`; `C/Expenses/Services/DefaultExpenseReportService.cs:418`; `C/YesSql/Locking/LockedChanges.cs:14-18` | `LockedChanges.ChangeLockedAsync` with a fresh read, and a test with two sessions | WP-02b, WP-31 |
| ABN-2 ✔ | Medium | **A posting rule's largest amount ignores currency.** A limit of 500 approves 500 of any currency, and the rule can then post it | `C/Invoicing/Services/BillingReviewService.cs:404-406`; `A/Invoicing/Models/BillingPostingRule.cs:32` | A currency on the rule; a rule without one matches the base currency only | WP-02a |

### Wrong results

| # | Size | Finding | Evidence | Fix | Package |
| --- | --- | --- | --- | --- | --- |
| EXN-1 ✔ | S | **Project margin leaves out labor logged on tasks.** The KPI loader gives time to a project only when it is charged to a project, and the task charge resolver returns an agreement or nothing. Actual cost is expenses only, so cost is understated and margin overstated. The budget is also passed as the contract value | `M/ProfessionalServices.Analytics/Services/ProfessionalServicesKpiDataLoader.cs:80-91,583`; `M/Projects/TimeTracking/ProjectTaskTimeChargeResolver.cs:45-64` | Map the entry's source to the task's project, as the project cost source does | WP-35 |
| EXN-2 ✔ | S | **Time accepted from an AI suggestion is not linked like logged time.** It is saved with source `Self` and the record as `ChargedTo`, which skips the charge resolvers and the ticket's party resolver. Billable time on a ticket then has no customer, and the second review reads the person's whole period as failing to post | `M/TimeTracker/AI/Suggestions/TimeEntrySuggestionKind.cs:183-195`; `C/TimeTracker/Services/DefaultTimeTrackerService.cs:1012`; `M/Tickets/TimeTracker/TicketTimeEntryPartyResolver.cs:29-31` | Save with the source and reference the record's owner uses; test accept, then post | WP-36 |
| EXN-3 ✔ | S | **First contact resolution counts the wrong tickets.** The loader uses the count of all public replies, the opening message included. An agent reply count exists and is indexed | `ProfessionalServicesKpiDataLoader.cs:281-288`; `C/Tickets/Services/DefaultTicketService.cs:314,552,567` | Publish and use `AgentReplyCount` | WP-35 |
| EXN-4 | M | **Labor cost uses one rate per person, taken on the last day**, and is zero when no entry names a role | `ProfessionalServicesKpiDataLoader.cs:214-237` | Each entry's cost from the rule the project cost source uses | WP-35 |
| EXN-5 | S | **Entitlement consumption treats every allowance as monthly** | `ProfessionalServicesKpiDataLoader.cs:340-343`; `Kpis/ProfessionalServicesKpiCalculator.cs:300-318` | Show each balance's own used amount and period | WP-35 |
| EXN-6 | S | **Satisfaction always shows every survey as answered** ("sent" is set to "has a score") | `ProfessionalServicesKpiDataLoader.cs:289-291` | Publish when a survey was sent, or remove the response rate | WP-35 |
| EXN-7 | M | **Past periods show today's backlog and unbilled work** | `Kpis/ProfessionalServicesKpiCalculator.cs:171-185,384-392` | Count as of the day, or label the figures as current | WP-35 |
| EXN-8 | S | **A trend draws "no data" as zero** | `Reports/ProfessionalServicesKpiReports.cs:180` | Leave a gap | WP-35 |
| EXN-9 | S | **The portal can miss approvals**: it filters the account's 100 newest waiting tickets for the viewer | `M/ProfessionalServices.Portal/Services/ProfessionalServicesPortalServices.cs:91,150-168` | Query by approver, or page until done | WP-37 |
| CDN-2 | S | **Ticket links have writers that skip the mirror**: a recipe or import writes the part only; the record link workflow tasks and recipe step write record links only | `M/Tickets/Recipes/TicketPartSchemaDefinition.cs:68`; `M/Resources/Workflows/RecordLinkTasks.cs:155` | A content handler that mirrors; refuse ticket-to-ticket kinds outside the ticket service | WP-12 |
| CDN-3 | S | **A failed link copy is silent**, though D-19 asks for a report to administrators | `C/Tickets/Services/TicketRecordLinksStep.cs:168-176` | Log the counts and notify | WP-12 |
| CDN-4 | S | **A refused recurring occurrence is used up without telling anyone** | `C/Tickets/Services/DefaultRecurringTicketService.cs:160,189,203` | Keep the last error on the schedule and show it | WP-12 |
| CDN-5 ✔ | S | **One RMM alert can open two tickets.** The ticket is created before the alert is saved; a failure between the two makes the retry open a second ticket | `C/Integrations.Rmm/Services/DefaultRmmAlertService.cs:143-164` | Stage the alert before the ticket | WP-04 |

### Structure

| # | Size | Finding | Evidence | Fix | Package |
| --- | --- | --- | --- | --- | --- |
| CDN-1 ✔ | S | **Record link lookups cannot seek their indexes.** The store filters by record id only, but both indexes start with the kind, so every link list scans the table | `C/YesSql/Records/RecordLinkIndex.cs:101-102`; `YesSqlRecordLinkStore.cs:55,71` | Index the id first; the table is new, so change its create step | WP-34 |
| EXN-10 | S | **A structured suggestion shows internal keys and record ids** as untranslated labels | `M/AI.Suggestions/Drivers/AISuggestionDisplayDriver.cs:73` | Each kind renders its fields through a driver | WP-27 |

### The plan and the industry

| # | Finding | Agreed |
| --- | --- | --- |
| PN-1 ✔ | Password rules are below NIST SP 800-63B-4: the recipe sets a minimum of 10 characters and keeps composition rules; the standard asks for 15 when a password is the only factor, no composition rules and a check against known compromised passwords | With P-07 in OD-12 |
| PN-2 | No handling rules for monitoring and backup alerts that arrive by e-mail: nothing matches, de-duplicates or closes on clear | Next: per-sender rules in `Tickets.Email` on `ConditionRule`, feeding the alert registry |
| PN-3 | No structured e-invoices, which some countries now require | A decision (OD-18): a format and transmission provider in Invoicing, or state that the accounting package issues the legal invoice |
| PN-4 | A customer's purchase order number cannot flow from an agreement, project or ticket to the invoice | Next |
| PN-5 | Counted quantities are never trued up after an in-advance charge | Next: an optional true-up line in Agreement Billing |
| PN-6 | Escalation chains cannot reach whoever is on call, though Calendars has an on-call event type | Next: one more action kind, with WP-23 |
| PN-7 ✔ | **APIs and webhooks the plan promises are not built**: no agreements, time, expenses or resource planning API, and no agreement, timesheet or change webhooks. Projects and rates have theirs | WP-00 marks them deferred in section 18; building them is a decision (OD-20) |
| PN-8 | The account audience for knowledge articles is not built; customer documentation depends on it | Next, in Content Access Control |
| PN-9 | Other things the plan names do not exist: a purchase order transmitter, a schedule optimizer, staff mapping at single sign-on. The recipe turns on no external sign-in | WP-00 corrects the plan |
| PN-10 | The plan never names Signatures or Proposals, which own signing and quote conversion on `main` | WP-00 updates M10 |

## 4.5 Answer to the question the review was asked

**Is the plan based on industry-standard products, best practice and the state of the art?**

- **Yes** for the ticket-to-invoice spine of products for managed service providers.
- **No** for project-services firms: those products were never compared (P-01).
- **Partly** for AI: assistive AI and agent protocols are planned and partly built; approval and oversight of unattended agent work are not.
- **Partly** for security: the session limits are stricter than the current standard; two-factor coverage and password rules are below current guidance.

**Is the code built from small reusable blocks?** Yes inside each block, and no finding of the implementation review was refuted. The second review made most fixes smaller: ten proposed extractions or moves turned out to have an owner or a helper already (`DeferredWork.Add`, `SourceAccessScope`, `StringTruncation`, `CurrencyCodes.All`, `RateRequest.Scopes`, the catalog controller's hooks, a shared list partial, an "installed on" link kind, `CalendarTime.ToLocal`, the seeded policy pattern). The rule that follows: before a package extracts anything, it searches for the behavior, not the name.

## 4.6 Corrections to the improvement plan

| # | Problem | Agreed |
| --- | --- | --- |
| PL-1 ✔ | No workflow builds or tests a pull request into the PSA branch: `pr_ci.yml` and `full_ci.yml` run for `main` and `release/**` only | Every package builds and tests locally and says what ran; a manual Full - CI run before merge. Adding the branch to the filters is a decision (OD-11) |
| PL-2 | Wave 1 did not close the security findings: S-02 (d), S-04, S-05 and S-20 sat in waves 2 and 3 | Four small packages in the first step (WP-31 to WP-34) |
| PL-3 ✔ | The browser journey rule named the wrong project. `AGENTS.md` requires `tests/CrestApps.OrchardCore.PlaywrightTests` | Rule corrected |
| PL-4, PL-13 | Packages that ran side by side edited the same files, and the lane table was not disjoint | A schedule by step with an explicit "after" for each package, and rules for the shared files |
| PL-5, PL-7 | WP-06 needed a currency contract from a later package; the currency move crossed 11 projects | Removed from WP-06; B-09 becomes a small fallback (WP-10c) |
| PL-6, PL-8, PL-14 | WP-07, WP-10, WP-12, WP-13, WP-16, WP-18, WP-20, WP-21, WP-25, WP-28, WP-29 and WP-30 were too large or mixed | Split; 31 packages become 59 |
| PL-9 | Parts of findings were in no package | Each is named in a package or dropped with a reason |
| PL-10 | The rules missed gates the repository already requires, above all golden data (D-18) | Section 3.1 rewritten |
| PL-11 | Packages depended on decisions not made | Each such package is marked blocked on its decision |
| PL-12 | WP-22 to WP-30 lacked changes, tests or "done when" | Completed |
| PL-15 | No rule for files every package touches | Section 3.2 |

## 4.7 What neither review checked

- Nothing was built or run. The race in ABN-1, the double ticket in CDN-5 and the posting failure in EXN-2 are read from the code.
- Most workflow activities, most recipe and deployment steps and most background tasks were sampled, not read.
- The product comparison rests on public help pages and release notes; how common a few capabilities are (zero-value covered lines, levelling) is uncertain.
- Whether a passkey sign-in satisfies a role's two-factor requirement in Orchard Core was not tested.
