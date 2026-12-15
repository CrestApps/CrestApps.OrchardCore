# ASVS 5.0 L2: Invoicing, estimates and billing review

WP16-T02. Module: `CrestApps.OrchardCore.Invoicing` (invoices, credit notes, estimates with public acceptance, billing review, the invoicing API, AI tools, the customer pages). Threat model: [billing and accounting](../threat-model-billing-and-accounting.md). How to read: [README](README.md).

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-2.2.1` Input checked against business rules | Proven | `CrestApps.OrchardCore.Tests.Invoicing.BillingReviewTests.Adjust_WithoutReason_Refused`, `CrestApps.OrchardCore.Tests.Invoicing.InvoiceIssueDateTests.ADateBeforeTheLastInvoice_IsRefused_WhenDatesMustBeChronological_AndTakesNoNumber` |
| `v5.0.0-2.3.1` Steps in order (draft, issued, paid, voided) | Proven | `CrestApps.OrchardCore.Tests.Invoicing.InvoiceLifecycleTests.CanEdit_OnlyADraft`, `CrestApps.OrchardCore.Tests.Invoicing.InvoiceLifecycleTests.CanVoid_AnOpenInvoice_OnlyWhileNothingIsPaid`, `CrestApps.OrchardCore.Tests.Invoicing.BillingReviewTests.Reverse_BeforeIssue_BackToApproved_AfterIssue_Refused` |
| `v5.0.0-2.3.3` All or nothing, once | Proven | `CrestApps.OrchardCore.Tests.Invoicing.BillingReviewTests.Post_Twice_PostsEachItemOnce`, `CrestApps.OrchardCore.Psa.IntegrationTests.BillingReviewPostingTests.Post_Twice_Once`, `CrestApps.OrchardCore.Psa.IntegrationTests.BillingReviewPostingTests.ReverseThenRepost_StillOnce` |
| `v5.0.0-2.3.4` Concurrency on money | Proven | `CrestApps.OrchardCore.Tests.Invoicing.InvoiceLedgerConsistencyTests.AConcurrentChangeToTheTransaction_FailsTheLedgerCommand_AndIsNotSwallowed`, `CrestApps.OrchardCore.Tests.Invoicing.InvoiceCommandServiceTests.Void_RightAfterAPaymentTheInvoiceDoesNotShowYet_IsRefused` |
| `v5.0.0-2.3.5` *(L3, met)* Another person approves large invoices and low margins | Proven | `CrestApps.OrchardCore.Tests.Invoicing.InvoiceApprovalTests.AnInvoiceAtTheApprovalAmount_IsIssuedOnlyOnceSomeoneElseApprovesIt`, `CrestApps.OrchardCore.Tests.Invoicing.AI.DecideInvoiceApprovalToolTests.DecideInvoiceApproval_RefusesTheCallersOwnSubmission`, `CrestApps.OrchardCore.Tests.Invoicing.EstimateMarginApprovalTests.ChangedAfterApproval_NeedsApprovalAgain` |
| `v5.0.0-8.2.1` Function-level access (API and AI tools) | Proven | `CrestApps.OrchardCore.Tests.Invoicing.InvoicingApiTests.WithoutThePermission_TheAnswerIsForbidden`, `CrestApps.OrchardCore.Tests.Invoicing.AI.IssueInvoiceToolTests.IssueInvoice_RefusesACallerWithoutIssueInvoices_AndOneWhoIsNotSignedIn`, `CrestApps.OrchardCore.Tests.Invoicing.AI.VoidInvoiceToolTests.VoidInvoice_RefusesACallerWithoutVoidInvoices_AndOneWhoIsNotSignedIn` |
| `v5.0.0-8.2.2` Data-level access (customers) | Proven | `CrestApps.OrchardCore.Tests.Invoicing.InvoiceVisibilityTests.TheCustomer_SeesTheIssuedInvoicesBilledToThemAndToTheirAccount_Only`, `CrestApps.OrchardCore.Tests.Invoicing.InvoicingApiTests.ACustomer_SeesOnlyTheirOwnIssuedInvoices_WithoutStaffsNote`, `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.NoUser_SeesAnotherAccountsRecords` (probe `MyInvoicesProbe`) |
| `v5.0.0-8.2.3` Field-level access (no costs on the public estimate, no staff notes for customers) | Proven | `CrestApps.OrchardCore.Tests.Invoicing.EstimateSignatureTests.PublicPage_NoCost`, `CrestApps.OrchardCore.Tests.Invoicing.InvoicingApiTests.ACustomer_SeesOnlyTheirOwnIssuedInvoices_WithoutStaffsNote` |
| `v5.0.0-9.x` Public links and AI preview tokens: signed, purpose-bound, one use, per user | Proven | `CrestApps.OrchardCore.Tests.Invoicing.InvoiceDeliveryTests.AShareLink_NamesItsInvoice_AndATamperedOneIsRefused`, `CrestApps.OrchardCore.Tests.Invoicing.AI.AIActionPreviewTokensTests.TakeAsync_TakesATokenOnce`, `CrestApps.OrchardCore.Tests.Invoicing.AI.AIActionPreviewTokensTests.TakeAsync_RefusesAnotherPurposeCallerOrFingerprint_AndAnExpiredToken`, `CrestApps.OrchardCore.Tests.Invoicing.AI.VoidInvoiceToolTests.VoidInvoice_RefusesATokenPreviewedByAnotherUser` |
| `v5.0.0-11.4.3` Integrity of signed documents | Proven | `CrestApps.OrchardCore.Tests.Invoicing.EstimateSignatureTests.SignatureHash_MatchesDocument` |
| `v5.0.0-14.2.4` No saved card charged by an AI tool | Proven | `CrestApps.OrchardCore.Tests.Invoicing.AI.IssueInvoiceToolTests.IssueInvoice_RefusesADraftThatChargesASavedCard` |
| `v5.0.0-1.2.10` *(L3)* CSV exports | Platform | [platform.md](platform.md#v1-encoding-and-sanitization) |

## Unproven

| Requirement | Plan |
| --- | --- |
| `v5.0.0-8.2.2` staff with View Invoices list every account's invoices | Invoice scope service on the Tickets pattern, probe on the admin list and the data set (gap G5) |
| `v5.0.0-16.3.x` issue, void, credit and write-off not in the Audit Trail | Audit Trail event provider for money events (gap G6) |
