---
sidebar_label: PSA Portal
title: PSA Portal
description: "The PSA Portal module: one client portal at /portal built from registered sections, account-wide request sharing, the approvals of an account's portal administrators, their second sign-in factor and the portal's rate limits."
user_manual: user-manual/service-desk/client-portal
---

The **PSA Portal** feature (`CrestApps.OrchardCore.Psa.Portal`, module `CrestApps.OrchardCore.Psa.Portal`) is the client portal of the PSA. It depends on Accounts, the Tickets Portal and Orchard Core's Rate Limits, and composes the pages other modules own; it adds no record of its own. Nothing outside the PSA modules references it.

## The portal page

`/portal` (route `PsaPortal`, signed-in users) shows the sections a user may open, in order. A section is registered with `AddPsaPortalSection(name, title, description, icon, url, position, administratorsOnly)`, which also adds it as a page section of the `PsaPortal` page (`AddPageSection`):

| Section | Leads to | Who |
| --- | --- | --- |
| **My Requests** | `~/account/requests` (Tickets Portal: one's own requests, and the account's for its administrators or when the account shares them) | Everyone |
| **Request a Service** | `~/account/requests/new` (the service catalog: ticket types, then categories offered to the account) | Everyone |
| **Help Center** | `~/help` (Knowledge Base, when it is on) | Everyone |
| **Approvals** | `~/portal/approvals` | Portal administrators |
| **People** | `~/account/members` (Accounts: invite people, change their role, remove them) | Portal administrators |
| **My Invoices** | `~/my-invoices` (Invoicing: the invoices billed to the account, to read, download and pay) | Portal administrators |
| **Agreements** | `~/account/agreements` (Agreements: the account's agreements and the balance of each entitlement in its current period) | Everyone, with Agreements on |
| **Projects** | `~/account/projects` (Project Portal: status, dates, milestones and change orders, which administrators approve or reject) | Everyone, with the Project Portal on |
| **Quotes** | `~/my-estimates` (Invoicing Estimates: the estimates sent to the account; each opens on its signed page to accept, sign or decline) | Portal administrators, with Estimates on |

The last four sections are registered by the portal's own startups when their feature is on (`[RequireFeatures]`); the pages belong to their modules: `MyAgreementsController` with `AgreementPortalService` (Agreements.Core), `ProjectPortalController` with `ProjectPortalService` (Projects.Core, feature `CrestApps.OrchardCore.Projects.Portal`), and `MyEstimatesController` with `EstimatePortalService` (Invoicing.Core). Each service reads the user's parties through `IPartyMembershipService`: agreements and projects of the accounts the user is a member of, estimates and change-order decisions only for billing access (an account's administrators). A record of another account is not found (404), drafts are never shown, and the portal models carry only what a customer may read: no prices of additions, costs, budget amounts, health comments, team or usage entries.

A portal administrator is an account member with the **Admin** role (`AccountMembersPart`); `PsaPortalAccess.GetViewerAsync` reads it through `IAccountMemberService`.

## Sharing an account's requests

The account's **Client Portal** part (`PsaPortalAccountPart.ShareTicketsWithMembers`, added to the Account type by the feature's migration) shares all the account's requests with its members. `PsaPortalTicketSharing` implements `ITicketPortalAccountSharing` (Tickets abstractions), which `TicketPortalAccess` asks for a plain member: such a member's viewer gets `SharedAccountId`, and the Tickets Portal lists and opens the account's requests on desks that serve customers (`TicketPortalViewer.OrganizationAccountId`). Without it, a member sees only their own requests; administrators always see the account's.

## Approvals

A service catalog category or ticket type's approval step can name **The account's administrators** (`TicketApprovalStepDefinition.AccountAdministrators`): `TicketApprovalStarter` adds the administrators of the ticket's account as the step's approvers. `/portal/approvals` lists the account's requests (desks that serve customers, waiting or on hold) whose current step waits for the administrator, and posts the decision to `ITicketService.DecideApprovalAsync` (`POST portal/approvals/{id}`, antiforgery, rate-limit group `psa-portal`, 60 a user in ten minutes). A request of another account, or one not waiting for the user, answers 404.

## Security

- **Two-factor sign-in:** `PortalAdministratorTwoFactorHandler` (an Orchard Core `ITwoFactorAuthenticationHandler`) requires a second factor of every portal administrator; with Orchard Core's two-factor feature on, one without a factor is sent to set one up. The Accounts feature's **Require two-factor sign-in** on the account (WP03) still requires it of all the account's members.
- **Scope:** every list and decision is filtered to the user's own account, as the Tickets Portal's lists are; the isolation harness has a probe of the shared account requests.
- **Rate limits:** the Tickets Portal's own limits apply to its pages; the portal's decisions have the `psa-portal` group.
