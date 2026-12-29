---
sidebar_label: Proposals
title: Proposals
user_manual: user-manual/commerce/proposals
description: "Lets a client sign an estimate online, with the master agreement when it isn't signed yet, and turns it once into an active agreement and its first invoice. Agreements can renew by a proposal too."
---

**Proposals** (`CrestApps.OrchardCore.Proposals`) makes an [estimate](invoicing.md#estimates) something a client signs online. What they sign becomes an active [agreement](agreements.md), billed by [Agreement Billing](agreements-invoicing.md), and a first invoice. A proposal is an estimate with more kept on it: there is no second quote record, number or list.

| Project | Holds |
| --- | --- |
| `CrestApps.OrchardCore.Proposals.Abstractions` | `ProposalTerms`, `ProposalOffer`, `ProposalSigning`, `ProposalConversion`, `ProposalSettings`, `IProposalConversionService`, `IProposalRenewalService`, `IProposalObserver`, `ProposalsPermissions`, and `GetProposalTerms()`, `GetProposalOffer()`, `GetProposalSigning()` and `GetProposalConversion()` of an `Estimate` |
| `CrestApps.OrchardCore.Proposals` | The **Proposals** feature, which depends on **Agreement Billing**, **Invoicing Estimates**, **Signatures** and **Waiver Signing Links** |

## What a proposal keeps

| Part of the estimate | Written | Holds |
| --- | --- | --- |
| `ProposalTerms` | While it is a draft | What staff chose: the signer, the agreement type, term, included hours, overage rate, renewal, how it is collected, and what the first invoice does |
| `ProposalOffer` | Once, when it is sent | The offer the client signs: the whole agreement as JSON, its days, the terms with their merge fields filled in, the master agreement it needs, what the first invoice comes to, what each recurring line is billed (`Charges`), the document as HTML, and a fingerprint |
| `ProposalSigning` | When the client first opens it | The signature requests: the proposal's own and the master agreement's |
| `ProposalConversion` | When it is signed | How far the conversion is, its next try and what it made |

## Sending freezes the offer

`IEstimateCommandService.SendAsync` runs the module's `IEstimateLifecycleHandler` before it saves, so the offer is frozen in the same transaction or the estimate isn't sent. Nothing reads the agreement type, the settings or `ProposalTerms` after that.

- The section with the **recurring** lines becomes the agreement. A proposal has at most one, and every recurring line must be in it. One-time lines go on the first invoice, except those of a section that becomes an order, which are paid with the order.
- The agreement gets the estimate's lines and currency, and the type's entitlements, renewal, coverage and rounding where the proposal says nothing. The recurring lines and milestones of the **type** are left out, since the client isn't shown them.
- What the recurring lines come to is asked of [Agreement Billing](agreements-invoicing.md#what-an-agreement-will-be-billed) itself, for the agreement as it would be made: the document shows how a part of a period is billed, the first and the last charge of each line, and all of them together with tax. The amounts, quantities and taxes of the lines are those of that forecast, so what the client signs is what the invoices come to.
- A **new line is billed by the day** for a part of a month, quarter or year. A line of a renewal goes on as its agreement bills it.
- A start **before today** on an agreement that is charged automatically, because the proposal or the settings say so, needs **Issue invoices** of whoever sends it: the days that are over are charged as soon as the client signs. A day that was still to come when it was sent, and is over when the client signs, is what they agreed to and is converted.
- The agreement's days and hours are counted in the site's time zone, which the offer keeps from when it was sent. An agreement that starts when it is signed starts on the day it was at the site, whoever signs and wherever they are. A renewal keeps the time zone of the agreement it renews.
- What other modules keep on the agreement is said as well, each in its own words: the visits of a Work Orders agreement with the price of one, or the service level of its tickets. The module that owns the terms writes them with `IAgreementPartDescriber.DescribeTermsAsync`. The invoice of a visit adds tax to its price, and the text says so. So does the text of an hour past the included ones and of a top-up, unless the prices of the site include tax.
- A line that can't be billed at the amount shown stops the proposal: no quantity, or a discount that doesn't divide over its quantity.
- **Terms** are rendered with restricted Liquid (no scripts, no site content) and the merge fields below. A field that doesn't exist, or has nothing to say in this proposal, stops it from being sent, with the field named.
- The **fingerprint** is a SHA-256 of every value of the offer and of the estimate's lines, totals, dates, credits and terms. It is printed in the document the client signs as **Document code**, so the signature covers it. The conversion works it out again and makes nothing when it differs. An [erasure](#follow-ups-workflows-and-personal-data) takes the signer out of the offer and the frozen agreement (`AgreementErasedUtc`). Only the names and notes of the agreement and its lines, and the places where the parts of modules hold personal data, are then left out of the comparison. Those places are worked out with `IAgreementPartPersonalData` when the proposal is sent, from all that is known about the signer then: their name, which is enough by itself, and the e-mail addresses and phone numbers of their record. They are kept in `AgreementPersonalPaths` and held by the fingerprint, so a visit price, a schedule or a service level is always compared. What nobody knew to be personal when the proposal was sent, such as a phone number the signer got later or one written another way than on their record, stays in the terms, as in the signed copy.

| Merge field | Text |
| --- | --- |
| `{{ Client.Name }}`, `{{ Client.SignerName }}`, `{{ Client.Email }}` | The client, the person who signs and their e-mail |
| `{{ Proposal.Number }}`, `{{ Proposal.Date }}`, `{{ Proposal.ValidUntil }}`, `{{ Proposal.OneTimeTotal }}` | The proposal |
| `{{ Plan.Name }}`, `{{ Plan.Price }}`, `{{ Plan.IncludedHours }}`, `{{ Plan.OverageRate }}` | The agreement's name, its recurring total per period, its hours and the price of an hour past them |
| `{{ Term.StartDate }}`, `{{ Term.Length }}`, `{{ Term.Renewal }}` | When it starts, how long it runs and how it renews |

### Who may send what

A proposal needs **Manage estimates**. Sending one that becomes an agreement also needs **Manage agreements**, or **Renew agreements** for a renewal; charging automatically, or issuing the first invoice, needs **Issue invoices**. The editor shows the terms a person may not set as read-only, ignores them when posted, and sending checks again. The client's request never decides anything but who signed: how the agreement is collected comes from the frozen offer.

## Signing

The estimate's link opens `/proposals/view/{token}`: the same signed token as the estimate's page, which redirects there. The page shows the proposal and, when this client hasn't signed the current version, the **master agreement** (a [waiver document](waivers.md) chosen in the settings), and takes one signature for both. The signatures, their evidence and the signed copies are those of [Signatures](signatures.md).

- The two are separate signature requests. When only one is signed, because the client closed the page or used another link, the page shows what is left, and nothing is converted until both are signed.
- Whether the master agreement is asked is decided when the client opens the proposal, with `IWaiverComplianceService`. A new version that needs signing again asks everyone again with their next proposal.
- Someone signed in with an e-mail address other than the signer's can't open it, and learns nothing about it.
- An expired, withdrawn, declined or revised proposal shows only that. Its signature requests are revoked first, under the estimate's lock, so a link that is still open can't sign it.
- A signed proposal can't be withdrawn, declined, revised or expired any more. **Mark accepted** is refused for a proposal: only the signature accepts it.

## The conversion

`IProposalConversionService.ConvertAsync(estimateId)` runs after the client signs, from whichever page, and again from the **Signed proposals** background task (every two minutes) while something is due. It holds a distributed lock of the proposal, saves its next try before it makes anything, and gives each step its own unit of work. Each step finds what an earlier try made:

1. Check that the proposal, and the master agreement when it needs one, are signed, that the signed document is the frozen one, and that the fingerprint matches.
2. For a renewal, `IAgreementRenewalService.RenewWithAsync` saves the frozen agreement as the next version. The agreement's id was chosen when the proposal was sent, so asking again finds it, whatever its state. A renewal that staff canceled, suspended or deleted before the rest was finished isn't made again (`ProposalConversion.RenewedUtc`).
3. Accept the estimate with the evidence of the signature. That makes the first invoice (or deposit invoice) once, less the prepayments the proposal shows.
4. Convert the recurring section into the agreement, by its frozen id, and record it on the estimate.
5. Activate the agreement and start its billing with `IAgreementBillingService.StartAsync`.
6. Issue the first invoice when the proposal says so and its total is the one the client signed. Otherwise it stays a draft, and the estimate's page says why.
7. Tell the `IProposalObserver`s, each of which must do nothing the second time.

The site makes all of this, not the client or the background task: staff decided it with their own permissions when they sent the proposal (`AgreementScopes.RunForSiteAsync`).

A step that fails is tried again after 2, 4, 8 minutes and so on, up to every 6 hours. The **Proposal** card of the estimate shows the reason, and **Try again now** runs it at once. One that can't even be begun waits its turn as well, and keeps no other proposal waiting.

When staff deleted, suspended or canceled the agreement before its billing started, the conversion is finished without billing, and the card says why. A suspended agreement is billed once it is active again.

A prepayment the client paid is on one proposal at a time, open or accepted and not converted yet: another proposal doesn't promise it again. Sending holds the lock of the prepayments, so two proposals sent at once don't either. The deposit of an estimate whose own work is still to be invoiced isn't offered.

### Closing one that can't be converted

Only the signature request tells whether a proposal is signed; the acceptance and the conversion come after it. Once it is signed, the estimate's page offers no **Mark declined**, **Revise** or **Cancel the estimate** (`IEstimateLifecycleHandler.CanCloseAsync`), and the commands refuse them.

A signed proposal can stay stuck: the client never signs the master agreement, or the agreement it renews was canceled or renewed another way. `IProposalConversionService.CloseAsync(estimateId, reason, userId)` closes it for good. It needs **Manage estimates** and **Manage agreements**, and a reason.

- It runs under the lock of the conversion, so a proposal is converted or closed, never both, and it is refused once an agreement or anything else was made of it. An invoice is in the way only while it counts: void or delete it, and the proposal can be closed.
- The estimate is canceled with the reason in its history, which frees its prepayments and the renewal. A master agreement that still waits is revoked. The signature and the signed copy stay.
- The client is told by e-mail (kind `ProposalClosed`, with `SignerName`, `Number`, `Reason` and `ViewUrl` for a template). A failed e-mail is tried again a few times; the card says when the client wasn't told.

## Renewal by a proposal

An agreement, or its type, can say **Renew by a proposal the client signs** (`AgreementRenewalPolicy.ByProposal`) instead of **Renew on its own at its end**. It then never renews by itself. When it comes within its notice, `IProposalRenewalService.CreateAsync` drafts a proposal with the next version's terms, its recurring prices raised by the uplift, for the person who signed before. **Settings** → **Proposals** can send it at once; one a person changed is never sent by itself. Neither is one that would start before today on an agreement that is charged automatically, as when the site was down until after the end: it stays a draft. So does one whose signer has no e-mail address. When the site can't send a proposal, for one of these reasons or because sending fails, it doesn't try again later, except at once when somebody else holds a lock: the observers are told with `OnRenewalFailedAsync`, before the end of the agreement or after it, so the account manager is notified, once for each draft. When the site stops between saving a draft and sending it, the draft stays, and nobody is told of that: only the notice that the agreement ends soon points to it. Signing it renews the agreement as a new version (`ParentAgreementId`). Without a signature, the agreement expires at its end.

A line of the renewal proposal names the line it renews (`SourceType` `AgreementLine`, `SourceId`), so the agreement goes on with it: its id, cost, own days, timing, how a part of a period is billed and where its quantity comes from. With the same id, the month, quarter or year where the two terms meet is billed once.

A quantity that comes from a quantity source goes on being **counted for each period**. The proposal shows today's count and what it comes to, says that it is counted each time, and doesn't let staff type another number.

## Settings, recipes and deployment

| Setting (`ProposalSettings`) | Meaning |
| --- | --- |
| `MasterAgreementDocumentId` | The waiver document each client signs with their first proposal. Empty means none |
| `SendRenewalProposals` | Whether renewal proposals are sent as soon as they are made. Off by default |

```json
{
  "name": "Settings",
  "ProposalSettings": {
    "MasterAgreementDocumentId": "4xmasteragreement000000000",
    "SendRenewalProposals": false
  }
}
```

The **Proposal settings** deployment step exports them. Import the waiver document with the same id first. Proposals are estimates, and are exported nowhere else.

| Permission | Allows |
| --- | --- |
| `ManageProposalSettings` | Changing the proposal settings |

## Follow-ups, workflows and personal data

- With [Follow-ups](follow-ups.md) on, the **Unsigned proposal** kind (`ProposalFollowUp`) e-mails the signer 2, 5 and 10 days after the proposal was sent, inside the kind's send window. Once the proposal is signed and only the master agreement is left, the e-mail asks for that one (`WaitingFor`). It stops when everything is signed, or the proposal is declined, withdrawn or expired, and when the person opted out of e-mail.
- With Workflows on, **Proposal Converted** (`ProposalConvertedEvent`, category **Invoicing**) starts when a signed proposal became its agreement and invoice, correlated by the estimate's id, with `EstimateId`, `Number`, `Client`, `SignerName`, `SignerEmail`, `SignedUtc`, `AgreementId`, `InvoiceId` and `RenewsAgreementId` in the input. [From a proposal to the payment](../contract-to-cash.md#example-workflows) has a workflow that creates the client's site and an onboarding ticket.
- `ProposalPersonalDataContributor` exports and erases the signer of a proposal, found by their e-mail address and by the record the proposal names. From an unsigned proposal, the frozen agreement, its summary and its document go. From a signed one, the person's name goes out of the frozen agreement as it does from an [agreement](agreements.md), and it can still be converted. The document they signed stays with [Signatures](signatures.md), which keeps what proves the agreement.

## What it doesn't do

- One proposal makes one agreement. Send two proposals for two agreements.
- The client takes the proposal or leaves it: there are no optional lines to choose.
- Coverage rules and notes of the agreement type apply to the agreement, but aren't printed. Say what matters in the terms.
- Agreement Billing takes whether prices include tax from Invoicing's settings. A proposal whose estimate says otherwise isn't sent.
