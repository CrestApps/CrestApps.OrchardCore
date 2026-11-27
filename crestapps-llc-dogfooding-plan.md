# Running CrestApps LLC on CrestApps.OrchardCore: gap analysis and building-block plan

Plan only. No production code has been written.

**Version 2 (2026-12-21).** Revised after the owner's decisions (section 9) and an independent design review by a separate Sonnet 5.5 reviewer at xhigh effort (section 10).

**What I read.**
- `main` at `24bdd38b61` (#1634).
- PR #1378 (the PSA plan, `docs/engineering/psa/*`).
- PR #1558 at `56e40cdb1d` (`ma/psa-platform-implementation-6c7235`).

**Path conventions.** Paths are relative to the repository root. `#1558:` marks files that exist only on that branch. "UNVERIFIED" means I could not confirm the point in code.

---

## 1. Executive summary

1. **What works today.** Main already runs most of the invoice side for a card-paying customer:
   - Invoicing: estimates with an online accept page, recurring plans, billable items, late fees, statements, PDF and share links, portal pay, receivables aging.
   - Transactions: ledger, reminder steps, card retries, receipts, offline payments.
2. **No ACH collection anywhere.** Banking writes Nacha **credit** files only, and Stripe is card only.
3. **No contract document on main.** Agreements tracks hours, with no price, terms, signing or billing link.
4. **Account-billed invoices cannot auto-charge today** (verified). A non-user bill-to is posted as a guest owner, and saved payment methods are keyed by user id. This blocks every B2B auto-pay, by card or ACH.
5. **#1558 has most of the contract layer.** It adds entitlements, recurring lines, renewal with uplift, amendments, Agreements Billing, and quotes that convert into agreements.

   It also has four problems:
   - Agreement plans are created as "issue only" and never auto-charge.
   - Overage can be billed twice when Time Approval is also on.
   - Billing is coupled inside the Agreements module.
   - Time logged straight into Time Tracker never draws included hours.
6. **Decisions made.** Nacha debit files through our own bank (ODFI), e-signature built in-house, contracts billed through Agreements + Invoicing, and higher upfront cost accepted for smaller reusable building blocks.
7. **Recommended path.** First build five reusable building blocks or seams:
   1. party-keyed payment methods;
   2. a late-resolution payment seam for multi-day settlement;
   3. Signatures (shared assent evidence and token-link signing);
   4. Payment Authorizations (mandates);
   5. Scheduled Follow-ups.

   Then extract from #1558: the Agreements model, an `Agreements.Invoicing` bridge module, and proposals. Then move all Nacha format code into a pure ACH library and add ACH Origination and Bank Debits, with a small `Checkout.BankDebits` bridge. Finish with tenant lifecycle workflow tasks.
8. **Placement.** Checkout stays the only way money comes in. Disbursements stays the only way it goes out. ACH is a **rail** both use. It is not a "Payments" module, which would grow into one large module.
9. **Testing.** Every PR includes a UX review, accessibility, mobile, error-state and Playwright browser checks. A Playwright harness PR comes first.
10. **Size.** About 77 working days for one developer, in 14 PRs. #1558 is paused until they land (D-12). Signing and billing by card are usable after about 42 days. Nacha ACH follows about 20 days later. Get the ODFI origination agreement started on day 1, because it takes weeks.

---

## 2. Investigation

### 2.1 Module inventory (main unless marked)

| Module | Purpose and key services | Data and extension points | Workflow activities | Maturity |
|---|---|---|---|---|
| **Agreements** | Contracts with an account that cover hours. Services: `IAgreementManager`, `IAgreementBalanceService`, `IAgreementObserver`, `IAgreementUsageProvider`, `IAgreementTermsValidator` | `Agreement`: period, `Status` (Draft/Active/Paused/Expired/Canceled), `AgreementHours` (Block or MonthlyAllowance), alerts at 80% and 100%, `AgreementsBackgroundTask`. `AccountId` is a plain string. No price, text, signing or renewal | None (Work Orders adds `ServiceAgreementExpiringEvent`) | Complete, narrow |
| **Agreements (#1558)** | Entitlements (Hours/Money/Incidents/Unlimited, rollover, top-ups, `OverageRate`); Additions (recurring lines, daily proration); `RenewalPolicy`; types; amendments; `SignedUtc`; statuses `PendingSignature`/`Renewed`. `AgreementCommands` handles Activate, SendForSignature, Sign, Suspend, Resume, Cancel, Renew, RenewDue | Migrations v1→5. The data-writing step `Agreements.EntitlementsFromHours`. Five data sets. Portal page `account/agreements`. The csproj references the Invoicing module and the Transactions, TimeTracker, Rates and AccountingSync abstractions | 14 events, 3 tasks | Built and tested |
| **Agreements Billing (#1558)** | `AgreementBillingService`: one Invoicing `RecurringPlan` per frequency and timing; overage at `OverageRate`; milestones | Plan always `Mode = Issue` (`AgreementBilling.cs:220`). Bill-to is an Account `PartyRef` (line 219), which cannot auto-charge (finding 4) | Through Invoicing | Built. Auto-pay is broken by design |
| **Invoicing** | Commands for invoices, estimates and credit notes; `IRecurringPlanService`, `IBillingService`, `IUsageService`, `ILateFeeService`, statements, PDF, share links, `IInvoicePrepaymentService` | `Invoice`, `Estimate` (`EstimateAcceptance`: typed name and plain-string IP), `RecurringPlan` (`IssueAndCharge`), `BillableItem`, tiered `UsageMeter`. `DefaultInvoiceCommandService` posts a non-user bill-to as `CustomerOwnerKind.Guest` with `OwnerId = invoice.ItemId` (lines 1087-1098) | 15 events, 6 tasks | Complete |
| **Invoicing (#1558)** | Billing review; estimate sections and Recurring/Labor lines; `EstimateSignature {Name, SignedUtc, IpHash, DocumentSha256}`; `IEstimateConversionTarget`; `MyEstimatesController`; `RecurringPlan.RunsOnEndDate` | `BillingReviewMigrations`; `EstimatesMigrations` v1→3 | 4 review tasks | Built |
| **Transactions** | `ITransactionCommandService` (offline payments, adjust, reverse, refund, charge saved method), `ISavedPaymentMethodChargeService`, reminders, payment terms, `IPaymentIssueRecorder` | `TransactionStatus` has no "processing" state. `ChargeAsync` clears `AutoCharge` on Pending, which drops retry context and lets reminders resume. No late Pending-to-Failed path. No dispute or return handler. `ChargeRetryDays [1,3,5]` are card-decline rules. Card-worded messages | 7 events, 3 tasks | Complete for cards |
| **Checkout** | `ICheckoutEngine`; provider interfaces for payment, recurring, saved methods, refunds, tenders | `CustomerPaymentMethod`/`SavedPaymentMethod` are card-shaped and **keyed by user id**. `PaymentVerificationResult` is Unknown/Succeeded/Failed only; Succeeded is terminal. Reconciliation runs every 5 minutes. The manifest depends on Commerce | None | Complete for cards |
| **Stripe** | Card checkout, recurring, terminal; webhooks through the provider inbox | `payment_method_data[type]=card`; no bank methods | 8 events | Complete for cards |
| **Subscriptions** | Plans, Stripe-owned schedule, past due with `DunningGraceDays` (7), installments, top-level tenant provisioning | No invoices, no plan change, no customer past-due notice | 7 events | Complete for self-serve sales |
| **Business Documents / Receipts / Pdf** | `AddBusinessDocumentKind`, `IBusinessDocumentPdfRenderer` (PdfPig) | Six kinds; templates cover branding only | — | Complete |
| **Waivers** | `IWaiverSignatureService`, `IWaiverComplianceService`, versioned sanitized-HTML documents | `WaiverSignature`: typed or drawn; no IP, user agent or hash; no PDF. Signing requires sign-in (`MyWaiversController` is `[Authorize]`) | None | New (#1500) |
| **Mailing Lists consent evidence** | `MailingListConsentEvidence` with `StoredRemoteAddress`, user agent and text version; `MailingListConsentProof` (exportable) | IP protected with `IRemoteAddressProtector` (registered in `CrestApps.OrchardCore.Core`) | — | Complete. The best evidence model on main |
| **Resources: SignaturePad** | `SignaturePad` shape and `signature-pad.js` | Used by Waivers and Surveys | — | Complete |
| **Approvals** | `AddApprovalType`, policies, stages, rule providers; `AllowRequesterToApprove` | Only Payroll uses it on main | 6 events, 4 tasks | Mature |
| **Banking** | Bank Accounts (`ProtectedValue` account number, audited reveal, verifiers, Plaid link), Checks, Disbursements (`IDisbursementService`, `IDisbursementProvider`), Direct Deposit (Nacha) | `NachaFileWriter`: credits 22/32, prenotes 23/33, optional offset 27/37; SEC PPD/CCD; no WEB, no service class 225, no same-day flag. Return reader R01–R29, no dishonored or contested returns. NOC C01–C07. Origin settings in `BankAccount.Properties`. Returns uploaded by hand. `MyBankAccountsController` is `[Admin]` and resolves through `IUserPartySource` | 27 events, 2 tasks | Mature, outbound only |
| **Plaid** | Linking and verification; Plaid Transfer credit payouts (`Type = "credit"` hard-coded) | Webhooks through the inbox | — | Complete |
| **Webhooks** | Durable, de-duplicated provider inbox; signed outbound webhooks | Many providers | — | Mature |
| **Data Pipelines** | File delivery steps (SFTP/FTP/web API, per the `ReadDisbursementBatchFileStep` docs) | Usable for ACH file transmission | — | Mature (Orchard Core) |
| **Tenant Hierarchy** | `ITenantHierarchyBroker` (create, set up, suspend, resume, features), `ParentTenantPolicy`; Platform is `DefaultTenantOnly` | `ChildTenantEntry` has no owner link to an account or contract | **None** | Mature |
| **CRM** | Leads, opportunities with stages, activities (Call/Task), `ConvertLeadTask`, Cadence follow-ups | No opportunity→estimate link on main (#1558 adds `OpportunityId`) | 1 event, 3 tasks | Complete |
| **Time Tracker** | `TimeEntry.ChargedTo` and `BilledInvoiceId` | Only Tickets (and Projects in #1558) set `ChargedTo` | None | Complete |
| **Reminders** | About 11 reminder-like background tasks in separate modules (Agreements, Calendars, Workforce, Transactions, Surveys, Dispatch, Memberships, Classifieds, Skills, Learning, Estimates expiry) | Calendars owns reminders for calendar occurrences only. The audit lists shift reminders against Calendar reminders as a duplicate (item 20, line 153) | — | Fragmented |
| **Browser tests** | Main has only `tests/CrestApps.OrchardCore.Telephony.PlaywrightTests` | The PSA Playwright suite (`PsaSiteFixture`, `PsaAccessibilityTests`) exists only in #1558 and depends on the `Psa` recipe | — | Missing |

### 2.2 PSA plan (#1378) against #1558, tagged for us

| Plan item | Built in #1558 | Needed now |
|---|---|---|
| M01 Record links, M02 Boards, M08 Knowledge Base, M12 Resource Planning, M14 Expenses, M15 CMDB, M16 Procurement, M18 Revenue recognition | Built (M18 out of scope) | No |
| M03 Approvals enhancements | Built (adds a RateLimits dependency) | No |
| M04 Accounts/CRM | Built | Only the opportunity→quote link |
| M05 Rates | Built (code read) | Later, with Time Approval |
| M06 E-mail OAuth/push, M07 Tickets enhancements | Built | Later |
| **M09 Agreements + Agreements.Billing** | Built (code read). Not auto-charged; overage can double-bill; coupled to Invoicing | **Yes**, as the Agreements model plus an `Agreements.Invoicing` bridge |
| **M10 Estimates as quotes** | Built (code read) | **Yes**: no Rates labor pricing, no margin approval, no Orders target |
| M11 Projects | Built | Later (Launch fee as a milestone) |
| M13 Time Approval | Built (code read) | Later |
| M17 Billing review | Built | Later |
| M19 AccountingSync / RMM | Built; live runs not done | Accounting later; RMM no |
| M20, M21 (Psa recipe), M22 (Psa.Portal), M23 (Psa.Analytics) | Built | Later. We use `account/agreements` and `my-invoices` directly, and Report Builder for MRR |
| WP00–WP16 | All "Done". WP16 pen test and DR drill not run | WP06 and WP07 now; WP03, WP08, WP13, WP14 later |

**Not in the PSA plan at all:** ACH, payment authorization, auto-pay on agreements, dunning, agreement signing, the audit credit, a tenant per client.

**Tenancy fit.** The plan's D-05 ("one tenant per provider; clients are Accounts") fits us. The CrestApps operations site is the provider tenant, and each client's product site is a child tenant.

**Plan inconsistency.** The #1558 copy of the plan contradicts itself about four deferred items. Its header table says they are built, and the code agrees.

### 2.3 PR #1558 risks
1. **Size.** 3,134 files, +270k/−4.7k lines, 289 commits (58 merges). Extraction must go file by file.
2. **Data-writing migrations.**
   - `Agreements.EntitlementsFromHours`.
   - `Tickets.AgreementCoverageFromTerms`.
   - `Tickets.BoardsToBoards`.
   - `Accounts.TeamReindex`.
   - Approvals turns on RateLimits.
3. **Breaking API changes.**
   - New interface members `IAgreementBalanceService.GetEntitlementBalancesAsync` and `ITimeTrackerService.SetWorkRoleAsync`.
   - The Tickets board API moved to Boards.
4. **Money types.** No double→decimal changes; money stays `decimal`.
5. **Duplications inside #1558.**
   - Three hour prices: Invoicing's typed rate, Rates, and `OverageRate`.
   - Time Approval next to Workforce timesheets.
   - Tickets.Email next to the manual conversation-to-ticket flow.
   - Billing Review next to the billable items list.
6. **Defects to fix before #1558 merges.**
   - Overage double billing (`AgreementBilling.cs:374-396` against `TimeEntryPostingService.cs:213-262`).
   - Agreement plans in Issue mode.
   - Account bill-to cannot auto-charge (pre-existing on main).
   - Agreements coupled to the Invoicing module.

---

## 3. Capability matrix (deliverable 2)

| # | Business flow step | Module(s) | Main status | With this plan | Evidence |
|---|---|---|---|---|---|
| 1 | Lead capture | CRM | Done | — | `LeadPart`, `ConvertLeadTask` |
| 2 | Discovery call | CRM activities, Scheduling | Done (configuration) | — | `OmnichannelActivity` |
| 3 | Proposal | Invoicing Estimates | Partial | Done (#1558 M10 extract) | `Estimate.cs` |
| 4 | Contract terms: price, term, hours, renewal | Agreements | Partial: hours only | Done (#1558 M09 extract) | `#1558:AgreementAddition.cs`, `AgreementLifecycleModels.cs` |
| 5 | Terms with merge fields, versioning | Estimate `Terms`, Waivers | Missing | Liquid-rendered terms, frozen into the signed hash (P8) | — |
| 6 | E-signature with evidence | Estimates, Waivers, Mailing Lists evidence | Partial: four incompatible shapes | Signatures building block (P3) | `EstimateAcceptance`, `EstimateSignature`, `WaiverSignature`, `MailingListConsentEvidence` |
| 7 | Signed PDF stored | Business Documents, Attachments | Partial | Certificate contributor; bytes in encrypted Attachments (P3) | `IAttachmentService` |
| 8 | Signed proposal → agreement and billing | Estimate conversion | Missing | Done (P7, P8) | `#1558:IEstimateConversionTarget` |
| 9 | Card setup | Stripe, Checkout | Done for users only | Party-keyed (P1) | `ISavedPaymentMethodStore.GetDefaultAsync(ownerId)` |
| 10 | ACH setup with authorization | Banking accounts and verifiers | **Missing** | Payment Authorizations (P4), Bank Debits (P11) | `BankAccount`, `IBankAccountVerifier` |
| 11 | First invoice, audit credit, launch fee | Invoicing prepayment, deposit | Done (configuration) | — | `IInvoicePrepaymentService.DeductAsync` |
| 12 | Recurring invoices | Invoicing Recurring | Done (manual plans) | Agreement-driven (P7) | `DefaultRecurringPlanService` |
| 13 | Auto-pay | `InvoiceAutoCharge` | **Broken for Account bill-to** | P1 + P2 + P7 | `DefaultInvoiceCommandService.cs:1087-1098` |
| 14 | Manual pay link | Share link, `MyInvoicesController` | Done | Bank option (P11) | — |
| 15 | Hours tracking | Agreements, Tickets | Partial: ticket time only | Tickets now; direct Time Tracker charging (backlog B4) | `TicketTimeChargeResolver` |
| 16 | Overage billing | Agreements Billing | Missing | Done, one owner (P7) | `#1558:AgreementBilling.cs:374` |
| 17 | Proration, upgrade, downgrade | Additions, amendments | Missing | Done (P6, P7) | `#1558:AgreementCommands.AmendAsync` |
| 18 | Renewal and expiry reminders | Agreements, Follow-ups | Partial | Done (P5, P6) | `#1558:AgreementExpiringEvent` |
| 19 | Unsigned proposal follow-up | — | Missing | Follow-ups (P5) | — |
| 20 | Payment due reminders | Transactions | Done | — | `TransactionReminderSettings` |
| 21 | Failed payment and dunning | Transactions | Partial (cards) | Late-resolution seam and return classifier (P2, P11) | `DefaultSavedPaymentMethodChargeService` |
| 22 | Past due → suspend service and tenant | Agreements, Tenant Hierarchy | Missing | Workflow tasks (P12) | `ITenantHierarchyBroker.SuspendChildAsync` |
| 23 | Receipts | Transactions.Receipts | Done | — | `PaymentReceiptTransactionPaymentHandler` |
| 24 | Hours running low | Agreements | Done | Per entitlement (P6) | `WarningPercents` |
| 25 | Upsell, follow-ups | CRM, Follow-ups | Partial | Configuration on P5 | — |
| 26 | Cancellation | Agreements | Partial | Done (P6, P7) | `#1558:AgreementCommands` |
| 27 | Create client tenant | Tenant Hierarchy | Partial (admin only) | Workflow task + owner link (P12) | `ChildTenantManager.CreateAsync` |
| 28 | Reporting: MRR, renewals, aging, burn-down | Reports | Partial | Agreement data sets (P6) + Report Builder views; ACH return rates (P10) | `ReceivablesAgingReport` |
| 29 | Audit trail | Several | Partial | Agreements (P6), ACH (P10), authorizations (P4) | — |

---

## 4. Gap analysis by focus area

**Templates and versioning.**
- The proposal (Estimate) is the order form. Its structured data comes from the recurring section: plan, price, hours, overage rate, term, renewal.
- `Terms` are rendered through the templated e-mail Liquid sandbox (`LiquidTemplatedEmailTemplates`, `LiquidModelValues`) when the proposal is sent, then frozen into the signed hash.
- The Master Services Agreement becomes a versioned Waivers document. It is signed through the shared token-link signing flow from P3, so no site account is needed.
- Waivers is not generalized into contracts. The catalog keeps contracts in Agreements.

**Signed PDF and evidence.**
- One shared evidence type: P3, Signatures. It covers method, signer, time, document version and SHA-256, consent text, user agent, and the IP through `IRemoteAddressProtector`/`StoredRemoteAddress`, with the tenant storage-mode setting as in Mailing Lists.
- The signed PDF is a Business Documents kind with a certificate-page contributor. Its bytes go in encrypted Attachments, owned by the signed record's `RecordRef`. History goes to the Timeline.

**E-signature: build, not buy.** Building on our own pieces costs $0 per signature, becomes a product feature, and gives an ESIGN/UETA-capable evidence trail. An attorney reviews the wording.

**Proposal → agreement → invoice → tenant.**
1. Accepting a proposal runs `IEstimateConversionTarget`.
2. The recurring section becomes an Agreement. The one-time section becomes the Launch invoice, less the audit prepayment.
3. The agreement goes Active.
4. The `Agreements.Invoicing` bridge creates the recurring plan, with auto-pay when the agreement says so.
5. A workflow creates the child tenant from the tier's recipe and links it through the TenantHierarchy owner link.

**Recurring billing.** Agreement-driven plans with daily proration, amendments, and overage posted once per closed period.
- Auto-pay needs P1: the payer is resolved through the transaction's `PayerKind`/`PayerId` and `IPartyBillingProfileService`, not a guest owner id.
- Subscriptions remains for self-serve product sales.

**ACH collection by Nacha debit.** This is the gap closed by P9–P11; the design is in section 5.4.

**Reminders.**
- One Scheduled Follow-ups building block (P5) replaces new per-module loops. Its first consumers are:
  - proposal follow-up;
  - payment setup missing;
  - renewal notice;
  - the hours upsell nudge.
- Migrating the existing loops onto it is a separate tracked plan (decision D-11).

**Reporting.**
- Aging and burn-down exist on main.
- Agreement register, recurring lines and balances come with P6. MRR is a Report Builder view.
- ACH return rates per originator come with P10.

**Permissions, audit and tenancy.**
- **Provider tenant:** the CrestApps operations tenant owns accounts, contracts, money, authorizations, ACH files and audit.
- **Child tenants:** each holds a client's product site. Its suspend and resume are driven by the parent.
- **Client access:** clients use the provider portal as account members. P1 and P11 add Account-aware, front-end payment-method and authorization pages; the admin-only `MyBankAccountsController` is not enough.
- **Self-approval:** `AllowRequesterToApprove` for a one-person firm.

---

## 5. Architecture (deliverable 5)

### 5.1 Contract lifecycle and owners

```
Lead → Opportunity → Proposal (Estimate) → signed → Agreement: Active → Renewal due → Renewed (new version) | Expired
(CRM)  (CRM)         Draft→Sent→Viewed→Accepted     (Agreements)  ├ overdue past grace → Suspended → Active
                     →Converted (Invoicing)                        └ cancel → Canceled
```

| Concern | Owner |
|---|---|
| Lead, opportunity | CRM |
| Proposal | Invoicing Estimates |
| Signature evidence and signing links | Signatures |
| Contract states | Agreements |
| Contract billing | `Agreements.Invoicing` bridge |
| Money owed | Invoicing |
| Money moved | Transactions |
| How money comes in | Checkout |
| How money goes out | Banking Disbursements |
| Consent to charge | Payment Authorizations |
| The ACH rail | ACH library + Banking features |
| Client sites | Tenant Hierarchy |
| Nudges | Scheduled Follow-ups |

### 5.2 Building blocks: new, extended, and why each is separate

| # | Building block | Projects | Why separate | Reused by |
|---|---|---|---|---|
| P1 | **Party-keyed payment methods** (extend) | Checkout.Abstractions/Core, Transactions | Saved methods keyed by user id block every B2B auto-charge | Invoicing, Bookings, Installments, Subscriptions, Bank Debits |
| P2 | **Late-resolution payment seam** (extend) | Checkout.Abstractions, Transactions.Abstractions/Core | ACH settles in days and returns weeks later; cards do not | Bank Debits; later Plaid debit and any slow rail |
| P3 | **Signatures** (new) | `Signatures.Abstractions`/`.Core` + module | Four incompatible evidence shapes today; no token-link signing | Estimates, Waivers, Agreements, Payment Authorizations, Surveys signature question, Mailing Lists consent evidence |
| P4 | **Payment Authorizations** (new) | `PaymentAuthorizations.Abstractions`/`.Core` + module | Consent to charge differs from consent to contact (`Consent`) and from a signature. It has a scope (rail, account, single or recurring, max amount, frequency), revocation and retention | Bank Debits, recurring card consent, Payroll direct-deposit enrollment, property-management rent, studio dues, tuition |
| P5 | **Scheduled Follow-ups** (new) | `FollowUps.Abstractions`/`.Core` + module, on `ILeasedWorkQueue` | Stops reminder loop number 12, 13, 14… | Estimates, Agreements, Bank Debits, and later the existing loops |
| P9 | **ACH library** (new, no module) | `Ach.Abstractions`/`.Core`: pure Nacha file model, writer and reader (credits and debits; PPD/CCD/WEB; service classes 200/220/225; same-day), return and NOC catalog with an action classifier, trace sequencing, `IBankingCalendar` (Federal Reserve holidays), `IAchFileTransport` | Format and rules are independent of who originates. Today the code is buried in `Banking.Core/DirectDeposit/Nacha*` | Banking Direct Deposit (credits), Bank Debits, future Plaid debits, Payroll |
| P10 | **ACH Origination** (feature) | Banking module feature + Banking.Core | Originator profiles move out of `BankAccount.Properties`. Also: file registry, duplicate-file guard, transmission (manual first, then Data Pipelines SFTP), return and NOC intake, return-rate report | Direct Deposit and Bank Debits |
| P11 | **Bank Debits** (feature) + **`Checkout.BankDebits` bridge** | Banking feature (`BankDebit`, `IBankDebitService`, `IBankDebitProvider`); bridge module implementing the Checkout payment, saved-method and refund providers | Banking never references Checkout and Checkout never references Banking; the bridge joins them | Invoicing, Subscriptions (offline), Bookings balances |
| P7 | **`Agreements.Invoicing` bridge** (new module) | Bridge only | #1558 makes every Agreements install pull Invoicing, Transactions, Business Documents and Taxation | Any business that bills contracts |
| P12 | **Tenant lifecycle workflow tasks + owner link** (extend) | Tenant Hierarchy | An open `RecordRef` owner on the child tenant entry, so it is not a field on Agreement; a property manager's building tenant reuses it | Any parent that sells sites |

**Why not one "Payments" module.**
- "Payments" spans cards, wallets, checks, ACH collection, ACH payouts, refunds and mandates. One module would become the large, coupled module the design priority forbids.
- The existing owners stay: Checkout (collect), Disbursements (pay out), Transactions (ledger).
- New concepts get small blocks: authorizations, the ACH format, follow-ups.

**Why ACH is a library plus Banking features, not a separate ACH module (decision D-1, decided 2026-12-21: inside Banking).**
- The 2026-11-15 decision put "anything to do with banking" in one Banking module with features. Bank accounts, origination screens, file registry and returns UI are shared by credits and debits, so they belong in that module.
- The rail logic itself moves into `Ach.Abstractions`/`.Core`. That library has no Orchard module, no Banking and no Checkout reference, so anything can reuse it.
- The reviewer preferred a separate `CrestApps.OrchardCore.Ach` module with Origination and Bank Debits features. That is also valid. It makes Banking's Direct Deposit depend on another module's Origination feature. Section 9 asks you to choose.

### 5.3 Dependency diagram

Arrows mean "references". `.Core` and `.Abstractions` projects never reference a module.

```
Parties.Abstractions ◄─ Banking.Abstractions (BankAccount) ◄─ Banking.Core
Ach.Abstractions ◄─ Ach.Core ◄─ Banking.Core (Direct Deposit credits, Origination, Bank Debits)
Signatures.Abstractions ◄─ Signatures.Core ◄─ Estimates/Invoicing.Core, Waivers.Core, PaymentAuthorizations.Core, MailingLists.Core
PaymentAuthorizations.Abstractions ◄─ Banking.Core (BankDebit.AuthorizationId), Checkout.BankDebits
Checkout.Abstractions + Transactions.Abstractions ◄─ Checkout.BankDebits (bridge) ─feature dep─► Banking (Bank Debits)
Agreements.Abstractions + Invoicing.Abstractions ◄─ Agreements.Invoicing (bridge)
FollowUps.Abstractions ◄─ Estimates, Agreements, Bank Debits (consumers register follow-up kinds)
TenantHierarchy (Platform) ◄─ workflow activities under [RequireFeatures(Workflows, Platform)]
Payroll, Marketplace, Plaid Transfer ─► IDisbursementService (unchanged)
```

### 5.4 Nacha debit design (decision: our own ODFI)

**Setup and authorization.**
- The client adds a bank account on a front-end, Account-aware page.
- Verification runs through the existing verifiers: Plaid link, prenote, or micro-deposits (a new verifier, sent as credits through Disbursements).
- The client declares the account type, which picks the SEC code: **CCD** for business accounts (our normal client), **WEB** for a consumer account authorized online.
- The client accepts the authorization text. That creates a `PaymentAuthorization` with Signatures evidence and a scope ("each invoice of agreement SA-00042, up to $X, monthly"). The client gets an e-mailed copy.
- `CanBeDebited` requires a Verified account **and** an active authorization.

**Origination.**
- `BankDebit` mirrors `Disbursement`: idempotency key, source `RecordRef` (the invoice transaction), payer `PartyRef`, `BankAccountId`, `AuthorizationId`, SEC, trace number, effective date, same-day flag, and status.
- Status moves Created → Batched → Transmitted → Settling → Cleared, or to Returned (with Unauthorized as a sub-kind).
- Batches are grouped by SEC, service class 225, descriptive data and effective date.
- Trace numbers come from `INumberSequence` per ODFI.
- Transmission starts as a manual download and upload to the bank portal. Later it goes through an `IAchFileTransport` over Data Pipelines SFTP/PGP, or the bank's API.

**Ledger mapping (through P2).**
- Origination marks the invoice payment **Processing**. The charge keeps its retry context, and reminders and late fees pause.
- After a configurable clearing hold on the banking calendar, the payment books as succeeded and a receipt is sent.
- A return **after** clearing posts a reversal through Transactions commands. It reopens the invoice, records a `PaymentIssue` and raises `PaymentReturned`.

**Returns and NOCs.**

| Return codes | Action |
|---|---|
| R01, R09 | Retry, at most two re-presentments (confirm the window with the ODFI) |
| R02, R03, R04 | Account unusable; ask the client for a new one |
| R05, R07, R10, R11, R29 | Revoke the authorization, notify, suspend auto-pay, flag for review |

- Add dishonored and contested returns (R61 and later) to the reader.
- Apply NOC corrections at the `BankAccount` within the window the Rules require.

**Monitoring.** A per-originator report on unauthorized, administrative and overall return rates, with configurable alert thresholds. Exposure and per-day limits come from the ODFI. Same-day ACH is configurable and off by default.

**Refunds.** A refund of a debit is an ACH credit through `IDisbursementService`. The bridge implements `ICheckoutPaymentRefundProvider` over it.

**For the attorney and the ODFI (not legal advice):**
- the origination agreement, due diligence and exposure limits;
- the CCD trading-partner agreement;
- WEB fraud screening and account validation, and data security;
- authorization wording, giving the client a copy, retention (two years after revocation is our working assumption; confirm), notice of varying amounts;
- Reg E for any consumer account;
- the annual Nacha audit;
- returned-item and late-fee enforceability, and Nevada contract text.

### 5.5 New interfaces, events and activities

| Block | Contracts | Events and activities |
|---|---|---|
| P1 | `ISavedPaymentMethodStore` keyed by `PartyRef`; payer resolution through `IPartyBillingProfileService`; user owners migrated | — |
| P2 | `TransactionAutoCharge` in-flight state; `PaymentVerificationResult` open failure kind (Retryable, MethodInvalid, AuthorizationRevoked); late-resolution callback; `IPaymentEvent.PaymentReturnedAsync` (default member); neutral saved-method wording | `TransactionPaymentReturnedEvent` |
| P3 | `AssentEvidence`, `ISignatureRequestService` (token link through `SignedTokenService`), `ISignatureObserver`, certificate contributor | `SignatureRequested`, `Signed`, `SignatureDeclined` events; `RequestSignatureTask` |
| P4 | `PaymentAuthorization`, `IPaymentAuthorizationService` (Record, Revoke, GetActiveFor, retention purge), `IPaymentAuthorizationObserver` | `AuthorizationGranted`, `AuthorizationRevoked` events |
| P5 | `AddFollowUpKind<T>`, `IFollowUpService.Schedule/Cancel`, `IFollowUpObserver` (send-once log, send window, pause) | `FollowUpDue` event; `ScheduleFollowUpTask`, `CancelFollowUpTask` |
| P7 | Collection mode on the agreement (Manual or AutoPay → `RecurringPlanMode`); single overage owner | `AgreementPaymentSetupMissing` follow-up kind |
| P9–P11 | `IAchFileWriter`/`Reader`, `IAchReturnClassifier`, `IBankingCalendar`, `IAchFileTransport`, `IBankDebitService`, `IBankDebitProvider`, `AchOriginatorProfile` | `BankDebitCreated`, `Transmitted`, `Cleared`, `Returned`, `AchFileTransmitted` events; `CreateBankDebitBatchTask`, `ApplyAchReturnsTask` |
| P12 | Owner `RecordRef` on `ChildTenantEntry` | `CreateChildTenantTask`, `SuspendChildTenantTask`, `ResumeChildTenantTask` |

---

## 6. Prioritized backlog and PR sequence (deliverables 4 and 6)

The order unblocks "sign a contract and bill it by ACH". Days are working days for one developer, each including tests, UX review and docs.

| PR | Scope | Size (days) | Depends on | Main risks |
|---|---|---|---|---|
| **P0** | Playwright harness: extract and generalize #1558's `PsaSiteFixture` and `PsaAccessibilityTests` into a shared `CrestApps.OrchardCore.PlaywrightTests` (recipe-driven site, `admin`/`Password1!`, desktop and 375×812, screenshots as artifacts) | M (4) | — | CI time |
| **P1** | Party-keyed payment methods and payer resolution, with a regression test that fails on main for an Account bill-to | M (5) | — | Migrating user-keyed methods |
| **P2** | Late-resolution payment seam | M (5) | P1 | Touches the card path; full regression |
| **P3** | Signatures block; migrate Estimate acceptance and signature, Waivers and Mailing Lists evidence; token-link signing; certificate page | L (8) | P0 | Migrating four shapes |
| **P4** | Payment Authorizations block | M (4) | P3 | Retention rules |
| **P5** | Scheduled Follow-ups block | M (5) | P0 | Overlap with Calendars and Cadence |
| **P6** | Agreements model, extracted byte-identical from #1558 without Billing | L (5) | P0 | Data migration; stripped integrations |
| **P7** | `Agreements.Invoicing` bridge: billing, overage (single owner), collection mode, conversion target | M (5) | P1, P6 | Becomes new-shape code that #1558 must adopt |
| **P8** | Proposals: extracted #1558 M10 subset, signing on P3, Liquid terms; MSA (a Waivers document) accepted on the same page; "renew by proposal" for agreement types that choose it (D-6) | L (8) | P3, P7 | Stripping Rates labor pricing |
| **P9** | ACH library: move the Nacha code out of `Banking.Core`; credits unchanged, with regression tests | M (4) | — | Payroll direct deposit regression |
| **P10** | ACH Origination: originator profiles, file registry, banking calendar, transport, returns and NOC intake, return-rate report | L (7) | P9 | Migrating origin settings |
| **P11** | Bank Debits + `Checkout.BankDebits` bridge + refunds through Disbursements | L (8) | P1, P2, P4, P10 | Compliance details; ODFI test file |
| **P12** | Tenant lifecycle tasks and owner link | M (4) | P7 | Default-tenant-only Platform |
| **P13** | Workflow and e-mail template examples in the docs; docs pages for every new block. Then, outside the repo, generate a one-time CrestApps import recipe (D-8) and run the pilot script on a blank site | M (5) | all | — |

**Total:** about 77 days.

**First milestone (about 42 days):** P0, P1, P2, P3, P6, P7, P8 and P12. Proposals are signed and billed, with card auto-pay working for Account clients.

**Second milestone (about 20 more days):** P4, P9, P10 and P11. Nacha ACH.

**Run in parallel from day 1 (business work):** ODFI origination agreement, attorney review packet, and Stripe account check for card fallback.

**Backlog after this plan:**

| Item | Size |
|---|---|
| B4: direct Time Tracker → agreement charging | S–M |
| Migrate the existing reminder loops onto Follow-ups (separate plan) | L |
| Rates, Time Approval, Billing Review and Psa.Analytics from #1558, after its defects are fixed | — |
| Plaid Transfer debits as a second `IBankDebitProvider` | M |

### Extraction rules (P6, P7 and P8)
- Copy unchanged files byte-identical from `56e40cdb1d`.
- Run a mechanical check per PR: `git diff 56e40cdb1d -- <extracted paths>` must be empty except a listed set of stripped hunks.
- Keep #1558's migration version numbers.
- Run `ModuleLayeringTests`, `ProjectReferenceRulesTests` and the Validation guards on the subset.
- #1558 is paused (D-12). It does not merge main after each extraction. Once this plan's PRs land, its remaining parts are rebuilt on top of these blocks as smaller PRs from its branch.

**Stripped from P6:**
- AccountingSync startup and prepaid revenue source;
- the Rates scope provider;
- account health and scope registrations;
- profitability, if it needs Rates.

**Stays on the paused #1558 branch, rebuilt later as small PRs:** Rates, Time Approval, Billing Review UI, Projects, Boards, Tickets enhancements, e-mail OAuth/push, Knowledge Base, Expenses, CMDB, Inventory, Resource Planning, AccountingSync, RMM, AI Suggestions, Psa, Psa.Portal, Psa.Analytics, record links, Approvals and Accounts enhancements.

**The rebuilt #1558 PRs must:**
- keep `Agreements.Invoicing` as the overage owner (D-4);
- build on P1 (party-keyed methods), P3 (Signatures) and P7 (bridge);
- remove `OverageRate` or make Rates the owner;
- retire Invoicing's typed hourly rate once Rates lands;
- decide Time Approval against Workforce timesheets;
- merge Tickets.Email with the manual conversation-to-ticket path;
- make Billing Review and the billable items list one page.

### Migrations and compatibility
- **P1:** migrates saved methods to `PartyRef` (user kind). Card behavior for users is unchanged.
- **P3:** keeps old evidence fields readable and new writes go to `AssentEvidence`. No PublicAPI baselines exist for these modules, so list the breaking members in the changelog.
- **P6:** runs `EntitlementsFromHours`.
- **P10:** moves origin settings out of `BankAccount.Properties` with a resumable step.
- **Recipes:** all recipe steps stay additive. Every new record gets recipe and deployment steps.

---

## 7. UX evaluation and browser testing (required in every PR)

**Every PR's body includes a UX checklist for each new or changed screen:**
- Layout, hierarchy and copy in sentence case.
- `<breadcrumb>`; admin lists through `<admin-list>` in both List and Grid layouts; form buttons in the bottom action bar.
- Dates through `ILocalClock` (never UTC).
- Empty, loading, error, expired-link, already-signed and revoked states.
- Console and network errors empty.

**Accessibility:**
- Keyboard-only pass with visible focus.
- Labels, contrast and target size.
- The scripted checks from P0.
- A screen-reader pass on the signature, authorization and pay pages.

**Mobile:** public pages (proposal, sign, pay, bank setup, authorization) at 375×812 with touch-size controls.

**Browser:** a Playwright journey per PR, plus a manual browser pass on a fresh site before handoff.

| PR | Screens to review | Journey |
|---|---|---|
| P1 | Account payment-methods page (front-end, Account member roles), invoice pay page | Account member saves a card; Account invoice auto-charges |
| P2 | Invoice "Processing" state, returned state, admin payment issue | Simulated slow settlement and late failure |
| P3 | Token signing page (drawn, typed, click; typed fallback when the pad is unusable), consent text, certificate PDF, expired, reused or wrong-person link | Sign on phone viewport; verify certificate |
| P4 | Authorization page, admin authorization list per party, revoke flow | Grant, view, revoke |
| P5 | Follow-up kind settings, per-record follow-up timeline | Schedule, send once, pause |
| P6 | Agreement editor and list, status moves, portal agreements page | Create, activate, view in portal |
| P7 | Collection mode, billing settings, plan run, "no payment method" state | Agreement → invoice → auto-charge |
| P8 | Proposal editor sections and recurring lines, public proposal page, conversion result | Send, view, sign, convert |
| P9 | Direct deposit batch screens (regression) | Payroll direct deposit unchanged |
| P10 | Originator profile, file registry, transmission, returns upload, NOC apply, return-rate report | Create file, upload returns |
| P11 | Bank setup and verification, authorization, pay-by-bank, Processing/Cleared/Returned on the invoice, batch release and download, refund | Full debit cycle, including a return |
| P12 | Workflow task editors, the client-site link, suspend and resume | Overdue → suspend → pay → resume |
| P13 | The full pilot script on a fresh site, with screenshots | Section 8 |

---

## 8. Our own business as the pilot

### 8.1 The one-time CrestApps import recipe (D-8)

No recipe ships for this. At the end (P13) I generate a one-time recipe JSON with the CrestApps tiers, prices, included hours, overage rates, uplift and grace days. You import it on a blank site through Orchard Core's recipe import. It is not committed. Operations run in a separate parent tenant (D-7), so there are two parts: a few steps in the Default tenant (Platform on, make the operations tenant a parent, its policy), then the recipe imported in the blank operations tenant. It contains:

**Features:** Crm, Accounts, Agreements, Agreements.Invoicing, Invoicing (+Estimates, Recurring, Billing, Collections), Transactions (+Payment Terms, Reminders, Receipts), Checkout, Checkout.BankDebits, Banking (+ACH Origination, Bank Debits), Payment Authorizations, Signatures, Follow-ups, Business Documents (+Pdf), Tickets (+Portal), Time Tracker, Scheduling, Waivers, Workflows, Notifications, Report Builder, Tenant Hierarchy Parent.

**Seed data:**
- Agreement types per tier: monthly plan with an Hours entitlement, an overage rate, a 12-month term, and the renewal choice per type (D-6).
- The MSA as a Waivers document (D-5).
- A payment term.
- Reminder steps.
- Grace days as a setting.

**Workflows:**
- Proposal accepted → create the client tenant and an onboarding task.
- Payment setup missing → follow-up.
- Invoice overdue past grace → suspend the agreement and the tenant; paid → resume.
- Agreement expiring → renewal notice and a CRM task.
- Hours at 80% → upsell e-mail.

### 8.2 Demo tenant test script

Run on a fresh local site, signed in as `admin` / `Password1!`, with a test ODFI file profile.

1. Import the one-time recipe on a blank site. Check features and seed data.
2. Create a lead. Convert it to an account, contact and opportunity. Log the discovery call.
3. Issue the audit prepayment invoice and pay it by test card. Check the receipt.
4. Send a proposal: a recurring plan line with included hours, overage rate, term and auto-renew, plus the Launch fee less the audit credit.
   - Let it sit unopened and check the follow-up is sent once.
5. Sign the proposal and the current MSA version through the token link on a phone viewport, without a site account.
   - Check the evidence, the certificate PDF and its hash.
   - Check the agreement is Active, the auto-pay plan exists, the Launch invoice is correct and the child tenant is created and linked.
6. The account member adds a bank account, verifies it and accepts the CCD authorization. Check the authorization record and the client's copy.
7. Run the plan. Check:
   - a bank debit is created and batched;
   - the file downloads and passes a Nacha format check;
   - the invoice shows Processing with no reminder or late fee;
   - after the clearing hold, it shows Paid and a receipt is sent.
8. Log ticket time past 80% and 100%. Check the notices, then check the overage is billed once on the next invoice.
9. Upload a return file with R01 for the next debit.
   - Check the invoice reopens, a retry is scheduled, dunning is sent and the payment issue is recorded.
   - Then upload R01 twice more and check there is no third re-presentment.
10. Upload R10 (unauthorized). Check the authorization is revoked, auto-pay is suspended and the item is flagged. After grace days, check the agreement and tenant are suspended.
11. The client adds and authorizes a new account and pays from the e-mail link. Check the invoice is Paid, the agreement is Active and the tenant is resumed.
12. Upload a NOC (C01). Check the bank account is corrected and audited.
13. Renewal: on an auto-renew agreement type, check the notice and the auto-renewal with uplift. On a "renew by proposal" type, check that a renewal proposal is sent, followed up and, once signed, renews the agreement as a new version. Make an upgrade amendment and check the prorated part-period bill.
14. Refund part of a payment. Check the ACH credit goes through Disbursements.
15. Reports: aging, burn-down, agreement register, MRR view, ACH return rates. All dates must show in the site's time zone.

---

## 9. Decisions

### Made on 2026-12-21
- **ACH:** Nacha debit files through our own ODFI.
- **E-signature:** built in-house.
- **Contract billing:** Agreements + Invoicing.
- **PR strategy:** no preference. This plan uses small PRs that match the building blocks.
- **D-1: the ACH features (ACH Origination, Bank Debits) live inside the Banking module**, built on the pure `Ach.Abstractions`/`.Core` library. This follows the 2026-11-15 "banking in one module with features" rule. There is no separate Ach module. The `Checkout.BankDebits` bridge stays a separate module, so Banking never references Checkout.
- **Principle:** higher upfront cost for smaller reusable building blocks and lower maintenance. In `AGENTS.md` and `CLAUDE.md` through PR #1636.
- **D-2: Payment Authorizations is its own small block** (`PaymentAuthorizations.Abstractions`/`.Core` + module). It records its assent through Signatures.
- **D-3: hours intake.** Clients file improvement requests as Tickets now. Direct Time Tracker → agreement charging (B4) comes later as its own PR.
- **D-4: `Agreements.Invoicing` owns hours overage.** It posts once per closed period at the agreement's rate. Time Approval and Rates only price time outside agreements.
- **D-5: the MSA is a versioned Waivers document.** It is signed once per client, and again when it changes materially, through P3's token-link signing on the same page as the first proposal. Waivers adopts token-link signing in P3.
- **D-6: renewal is chosen per agreement type.** Auto-renew with uplift is the default. The other choice is a renewal proposal the client signs again. P8 gains "renew by proposal": a renewal estimate built from the agreement's lines, whose conversion renews the agreement (`ParentAgreementId`).
- **D-7: CrestApps operations run in a separate operations tenant** (changed 2026-12-21). The Default tenant holds only the Platform feature and makes the operations tenant a parent; client sites are children of the operations tenant. The first choice, the Default tenant, is not possible: Tenant Hierarchy never lets it be a parent.
- **D-8: no private recipe now.** At the end, generate a one-time recipe with the CrestApps tiers and settings. You import it on a blank site through Orchard Core's recipe import. It is not committed or shipped.
- **D-9: same-day ACH is off at launch.** The flag and settings are built.
- **D-10: verification uses Plaid link or micro-deposits,** with a prenote only as a fallback.
- **D-11: migrating the ~11 existing reminder loops onto Follow-ups is a separate tracked plan,** linked from this one. This plan builds the block with its new consumers only.
- **D-12: #1558 is paused** until this plan's PRs land. Its remaining parts are then rebuilt on top of these building blocks as smaller PRs from its branch. Each rebuilt PR fixes the defects listed in section 6 (overage owner, Issue-only plans, Agreements coupled to Invoicing).

### Still open
None.

**For an attorney, CPA or the ODFI:**
- ESIGN, and UETA as adopted in Nevada (NRS chapter 719, UNVERIFIED).
- Nacha WEB/CCD rules, authorization wording, retention, return-rate limits, the annual audit.
- Reg E for consumer accounts.
- Auto-renewal notices; late-fee and returned-item fees.
- Nevada sales tax on services.

---

## 10. Independent review: what changed

A Sonnet 5.5 reviewer at xhigh effort reviewed version 1 against main and #1558. I checked its critical finding in code.

| Finding | Verdict | Change |
|---|---|---|
| C1: Account bill-to invoices cannot auto-charge (`DefaultInvoiceCommandService.cs:1087-1098`; user-keyed `ISavedPaymentMethodStore`) | **Confirmed** | New P1 before everything that charges |
| C2: v1 was still a Stripe ACH design | Agreed | Sections 1, 4, 5, 6, 8 and 10 rewritten for Nacha debits |
| C3: The Checkout/Transactions seam drops retry context on Pending, has no late failure path and no return handling | Agreed | New P2 |
| M1: ACH buried in Banking's Direct Deposit | Agreed in part | Pure ACH library (P9); the features stay in Banking (D-1, decided) |
| M2: `PaymentAuthorization` misplaced in Payments.Abstractions/Checkout | Agreed | Own block (P4) |
| M3: `SignatureEvidence` in the solution-wide Abstractions, wrong IP protector, at least five evidence copies | Agreed | Signatures block (P3) using `IRemoteAddressProtector`, migrating the copies |
| M4: Billing coupled inside Agreements | Agreed | `Agreements.Invoicing` bridge (P7) |
| M5: New reminder loops despite "no new engine"; the audit citation was wrong | Agreed | Follow-ups block (P5); D-11 |
| M6: Extraction risks | Agreed | Mechanical diff check, migration numbering, adoption list for #1558 |
| M7: No UX or browser testing plan; no harness on main | Agreed | P0 and section 7 |
| M8: Client-site link on Agreement couples it to tenants | Agreed | Owner `RecordRef` on the tenant entry (P12) |
| Minor: CrestApps names in a shipped recipe, Checkout pulls Commerce, `Agreement.AccountId` as a plain string, signed PDF storage, schedule inconsistency | Agreed | Generic recipe; noted; Attachments storage; 30-day schedule dropped |

**Corrections to v1 claims:**
- There are about 11 reminder loops, not 15. Audit item 20 is the shift-reminder defect.
- IP evidence uses `IRemoteAddressProtector`.
- SFTP is available through Data Pipelines.
- There are five evidence shapes, not three.
- Checkout's saved methods are user-keyed.
